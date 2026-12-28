using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Repositories;
using DahuaMachineDocking.Sdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DahuaMachineDocking.Platform.KrSetting.Jobs
{
    /// <summary>
    /// KrSetting：队列模式 · 平台回执定时任务。
    ///
    /// <para>
    /// 队列模式（<c>Platform:KrSetting:QueueMode:Enabled=true</c>）下，同步编排只负责把人员 / 门禁 / 请假命令入队，
    /// 不立即回传平台。回执元数据独立落在 KR 平台回执库（<see cref="IKrPlatformReceiptRepository"/>），
    /// 本任务按 <c>Platform:KrSetting:Crontab:PlatformReceipt</c> 周期扫描待回执登记，
    /// 整批结束后按 <c>TaskId</c> 从通用任务库取执行结果，聚合成 <see cref="PlatformReceiptContext"/> 交给平台适配器回传。
    /// </para>
    /// </summary>
    public sealed class KrPlatformReceiptJob : CronBackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IKrPlatformReceiptRepository _receipts;
        private readonly IDeviceTaskRepository _tasks;
        private readonly IPlatformIntegration _platform;
        private readonly KrSettingQueueModeOptions _options;

        public KrPlatformReceiptJob(
            IKrPlatformReceiptRepository receipts,
            IDeviceTaskRepository tasks,
            IPlatformIntegration platform,
            KrSettingQueueModeOptions options,
            IConfiguration configuration,
            ILogger<KrPlatformReceiptJob> logger)
            : base(
                configuration,
                logger,
                PlatformCronKeys.For(platform.ProviderId, PlatformCronKeys.PlatformReceipt),
                $"{platform.ProviderId} 平台回执")
        {
            _receipts = receipts;
            _tasks = tasks;
            _platform = platform;
            _options = options;
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            var pending = await _receipts.QueryPendingAsync(_options.ReceiptBatchSize, cancellationToken);

            if (pending.Count == 0)
            {
                return;
            }

            var timeout = TimeSpan.FromMinutes(Math.Max(_options.ReceiptTimeoutMinutes, 1));
            var now = DateTime.Now;

            // 同一批任务的批次号相同（一轮平台同步 = 一个批次），分组后逐批判断
            var batches = pending
                .Where(r => !string.IsNullOrWhiteSpace(r.BatchId))
                .GroupBy(r => r.BatchId)
                .ToList();

            int sent = 0, failed = 0, waiting = 0;

            foreach (var group in batches)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var batch = await _receipts.QueryByBatchAsync(group.Key, cancellationToken);

                if (batch.Count == 0)
                {
                    continue;
                }

                var pendingIds = batch
                    .Where(r => r.State == KrReceiptState.Pending)
                    .Select(r => r.Id)
                    .ToList();

                if (pendingIds.Count == 0)
                {
                    continue;
                }

                var taskIds = batch.Select(r => r.TaskId).ToList();
                var deviceTasks = await QueryTasksAsync(taskIds, cancellationToken);
                var taskById = deviceTasks.ToDictionary(t => t.TaskId, StringComparer.OrdinalIgnoreCase);

                bool allFinished = batch.All(r =>
                    !taskById.TryGetValue(r.TaskId, out var task) || IsFinished(task));
                bool timedOut = now - batch.Min(r => r.CreatedAt) >= timeout;

                if (!allFinished && !timedOut)
                {
                    // 还有任务在跑：短暂延后，让其它批次排上扫描窗口
                    await _receipts.UpdateAsync(
                        pendingIds,
                        KrReceiptState.Pending,
                        incrementAttempts: false,
                        nextAttemptAt: now.AddMinutes(1),
                        ct: cancellationToken);

                    waiting++;
                    continue;
                }

                string deviceSn = deviceTasks.FirstOrDefault()?.DeviceSn ?? string.Empty;
                string? channel = group.First().Channel;

                var (success, error) = await SendAsync(deviceSn, channel, batch, taskById, cancellationToken);

                if (success)
                {
                    await _receipts.UpdateAsync(
                        pendingIds,
                        KrReceiptState.Sent,
                        incrementAttempts: true,
                        ct: cancellationToken);

                    sent++;
                    LogHelper.Platform.Info(
                        $"平台回执已发送：设备 {deviceSn} 通道 {channel} 共 {batch.Count} 条（成功 {batch.Count(r => taskById.TryGetValue(r.TaskId, out var t) && t.Status == DeviceTaskStatus.Succeeded)}，失败 {batch.Count(r => !taskById.TryGetValue(r.TaskId, out var t) || t.Status != DeviceTaskStatus.Succeeded)}）");
                }
                else
                {
                    int attempts = batch.Max(r => r.Attempts) + 1;
                    int maxAttempts = Math.Max(_options.ReceiptMaxAttempts, 1);

                    if (attempts >= maxAttempts)
                    {
                        await _receipts.UpdateAsync(
                            pendingIds,
                            KrReceiptState.Failed,
                            incrementAttempts: true,
                            ct: cancellationToken);

                        failed++;
                        LogHelper.Error($"平台回执失败（已达最大尝试次数 {maxAttempts}）：设备 {deviceSn} 通道 {channel}：{error}");
                    }
                    else
                    {
                        var delay = TimeSpan.FromSeconds(Math.Max(_options.ReceiptRetrySeconds, 10) * attempts);

                        await _receipts.UpdateAsync(
                            pendingIds,
                            KrReceiptState.Pending,
                            incrementAttempts: true,
                            nextAttemptAt: now.Add(delay),
                            ct: cancellationToken);

                        failed++;
                        LogHelper.Warn($"平台回执失败，{delay.TotalSeconds:0} 秒后重试：设备 {deviceSn} 通道 {channel}：{error}");
                    }
                }
            }

            if (sent > 0 || failed > 0)
            {
                LogHelper.Platform.Info($"平台回执一轮结束：已发送 {sent} 批，失败 {failed} 批，等待中 {waiting} 批");
            }
        }

        private static bool IsFinished(DeviceTask task)
            => task.Status is DeviceTaskStatus.Succeeded or DeviceTaskStatus.Failed or DeviceTaskStatus.Canceled;

        private async Task<List<DeviceTask>> QueryTasksAsync(
            IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken)
        {
            var ids = taskIds as ISet<string> ?? taskIds.ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 回执库与任务库分开，按 TaskId 批量取回执行结果
            var tasks = new List<DeviceTask>();
            const int chunkSize = 200;

            foreach (var chunk in ids.Chunk(chunkSize))
            {
                tasks.AddRange(await _tasks.QueryByIdsAsync(chunk, cancellationToken));
            }

            return tasks;
        }

        /// <summary>按通道组装回执上下文并委托平台适配器发送；返回 false 表示需要重试。</summary>
        private async Task<(bool Success, string? Error)> SendAsync(
            string deviceSn,
            string? channel,
            List<KrPlatformReceipt> batch,
            Dictionary<string, DeviceTask> taskById,
            CancellationToken cancellationToken)
        {
            var items = batch
                .Select(r => ToReceiptItem(r, taskById.TryGetValue(r.TaskId, out var t) ? t : null))
                .ToList();
            var firstMeta = ReadMeta(batch[0]);

            var context = new PlatformReceiptContext
            {
                ProviderId = batch[0].ProviderId,
                Channel = channel ?? string.Empty,
                MachineSn = deviceSn,
                BatchId = batch[0].BatchId,
                Items = items,
            };

            try
            {
                await _platform.SendReceiptAsync(context, cancellationToken);
                return (true, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        private static PlatformReceiptItem ToReceiptItem(KrPlatformReceipt receipt, DeviceTask? task)
        {
            var meta = ReadMeta(receipt);

            return new PlatformReceiptItem
            {
                Success = task?.Status == DeviceTaskStatus.Succeeded,
                ErrorMessage = task?.ErrorMessage,
                FinishedAt = task?.FinishedAt,
                DataId = meta?.DataId,
                PlatformId = meta?.PlatformId,
                ReturnDataType = meta?.ReturnDataType ?? 0,
                PersonType = meta?.PersonType,
                SourceIdList = meta?.SourceIdList,
                SourceIdList1 = meta?.SourceIdList1,
                RawResultJson = task?.ResultJson,
                PersonDetail = ReadDetail(task),
            };
        }

        private static KrReceiptMeta? ReadMeta(KrPlatformReceipt receipt)
        {
            if (string.IsNullOrWhiteSpace(receipt.MetaJson))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<KrReceiptMeta>(receipt.MetaJson, JsonOptions);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static PersonSyncDetail? ReadDetail(DeviceTask? task)
        {
            if (string.IsNullOrWhiteSpace(task?.ResultJson))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<PersonSyncDetail>(task.ResultJson, JsonOptions);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
