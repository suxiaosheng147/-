using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.Platform;
using DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos;
using System.Text.Json;

namespace DahuaMachineDocking.Customize
{
    /// <summary>
    /// Customize：队列模式 · 平台回执定时任务。
    ///
    /// <para>
    /// 队列模式（<c>QueueMode:Enabled=true</c>）下，同步编排只负责把人员 / 门禁 / 请假命令入队，
    /// 不立即回传平台。本任务按 <c>Crontab:PlatformReceipt</c> 周期扫描待回执任务，
    /// 整批结束后聚合为 <see cref="PlatformReceiptContext"/> 交给当前平台适配器回传；
    /// 重试/退避/超时语义保持不变。
    /// </para>
    /// </summary>
    public sealed class PlatformReceiptJob : CronBackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly DeviceTaskQueue _tasks;
        private readonly IPlatformIntegration _platform;
        private readonly QueueModeOptions _options;

        public PlatformReceiptJob(
            DeviceTaskQueue tasks,
            IPlatformIntegration platform,
            QueueModeOptions options,
            IConfiguration configuration,
            ILogger<PlatformReceiptJob> logger)
            : base(configuration, logger, "Crontab:PlatformReceipt", "平台回执")
        {
            _tasks = tasks;
            _platform = platform;
            _options = options;
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            if (!_options.Enabled)
            {
                return;
            }

            var pending = await _tasks.QueryReceiptPendingAsync(_options.ReceiptBatchSize, cancellationToken);

            if (pending.Count == 0)
            {
                return;
            }

            var timeout = TimeSpan.FromMinutes(Math.Max(_options.ReceiptTimeoutMinutes, 1));
            var now = DateTime.Now;

            // 同一批任务的批次号相同（一轮平台同步 = 一个批次），分组后逐批判断
            var batches = pending
                .Where(task => !string.IsNullOrWhiteSpace(task.ReceiptBatchId))
                .GroupBy(task => task.ReceiptBatchId!)
                .ToList();

            int sent = 0, failed = 0, waiting = 0;

            foreach (var group in batches)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var batch = await _tasks.QueryReceiptByBatchAsync(group.Key, cancellationToken);

                if (batch.Count == 0)
                {
                    continue;
                }

                var pendingIds = batch
                    .Where(task => task.ReceiptState == PlatformReceiptState.Pending)
                    .Select(task => task.TaskId)
                    .ToList();

                if (pendingIds.Count == 0)
                {
                    continue;
                }

                bool allFinished = batch.All(IsFinished);
                bool timedOut = now - batch.Min(task => task.CreatedAt) >= timeout;

                if (!allFinished && !timedOut)
                {
                    // 还有任务在跑：短暂延后，让其它批次排上扫描窗口
                    await _tasks.UpdateReceiptAsync(
                        pendingIds,
                        PlatformReceiptState.Pending,
                        incrementAttempts: false,
                        nextAttemptAt: now.AddMinutes(1),
                        cancellationToken: cancellationToken);

                    waiting++;
                    continue;
                }

                string deviceSn = group.First().DeviceSn;
                string? channel = group.First().ReceiptChannel;

                var (success, error) = await SendAsync(deviceSn, channel, batch, cancellationToken);

                if (success)
                {
                    await _tasks.UpdateReceiptAsync(
                        pendingIds,
                        PlatformReceiptState.Sent,
                        incrementAttempts: true,
                        cancellationToken: cancellationToken);

                    sent++;
                    LogHelper.Platform.Info(
                        $"平台回执已发送：设备 {deviceSn} 通道 {channel} 共 {batch.Count} 条（成功 {batch.Count(task => task.Status == DeviceTaskStatus.Succeeded)}，失败 {batch.Count(task => task.Status != DeviceTaskStatus.Succeeded)}）");
                }
                else
                {
                    int attempts = batch.Max(task => task.ReceiptAttempts) + 1;
                    int maxAttempts = Math.Max(_options.ReceiptMaxAttempts, 1);

                    if (attempts >= maxAttempts)
                    {
                        await _tasks.UpdateReceiptAsync(
                            pendingIds,
                            PlatformReceiptState.Failed,
                            incrementAttempts: true,
                            cancellationToken: cancellationToken);

                        failed++;
                        LogHelper.Error($"平台回执失败（已达最大尝试次数 {maxAttempts}）：设备 {deviceSn} 通道 {channel}：{error}");
                    }
                    else
                    {
                        var delay = TimeSpan.FromSeconds(Math.Max(_options.ReceiptRetrySeconds, 10) * attempts);

                        await _tasks.UpdateReceiptAsync(
                            pendingIds,
                            PlatformReceiptState.Pending,
                            incrementAttempts: true,
                            nextAttemptAt: now.Add(delay),
                            cancellationToken: cancellationToken);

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

        /// <summary>按通道组装回执上下文并委托平台适配器发送；返回 false 表示需要重试。</summary>
        private async Task<(bool Success, string? Error)> SendAsync(
            string deviceSn, string? channel, List<DeviceTask> batch, CancellationToken cancellationToken)
        {
            var items = batch.Select(ToReceiptItem).ToList();
            var firstMeta = ReadMeta(batch[0]);

            var context = new PlatformReceiptContext
            {
                ProviderId = firstMeta?.ProviderId ?? _platform.ProviderId,
                Channel = channel ?? string.Empty,
                MachineSn = deviceSn,
                BatchId = batch[0].ReceiptBatchId ?? string.Empty,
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

        private static PlatformReceiptItem ToReceiptItem(DeviceTask task)
        {
            var meta = ReadMeta(task);

            return new PlatformReceiptItem
            {
                Success = task.Status == DeviceTaskStatus.Succeeded,
                ErrorMessage = task.ErrorMessage,
                FinishedAt = task.FinishedAt,
                DataId = meta?.DataId,
                PlatformId = meta?.PlatformId,
                ReturnDataType = meta?.ReturnDataType ?? 0,
                PersonType = meta?.PersonType,
                SourceIdList = meta?.SourceIdList,
                SourceIdList1 = meta?.SourceIdList1,
                RawResultJson = task.ResultJson,
                PersonDetail = ReadDetail(task),
            };
        }

        private static PlatformReceiptMeta? ReadMeta(DeviceTask task)
        {
            if (string.IsNullOrWhiteSpace(task.ReceiptMetaJson))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<PlatformReceiptMeta>(task.ReceiptMetaJson, JsonOptions);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static PersonSyncDetail? ReadDetail(DeviceTask task)
        {
            if (string.IsNullOrWhiteSpace(task.ResultJson))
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
