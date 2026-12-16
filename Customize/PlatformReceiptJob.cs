using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;
using System.Text.Json;

namespace DahuaMachineDocking.Customize
{
    /// <summary>
    /// Customize：队列模式 · 平台回执定时任务。
    ///
    /// <para>
    /// 队列模式（<c>QueueMode:Enabled=true</c>）下，<c>SyncInformation</c> / <c>SyncAuthRuleInformation</c>
    /// 只负责把人员 / 门禁 / 请假操作入队，<b>不再立即回传平台</b>。本任务按
    /// <c>Crontab:PlatformReceipt</c> 周期扫描待回执任务：
    /// </para>
    /// <list type="number">
    /// <item>按 <c>ReceiptBatchId</c> 取整批任务；</item>
    /// <item>整批都已结束（成功 / 失败 / 取消）→ 聚合成平台要求的报文回传；</item>
    /// <item>仍有任务在跑 → 本轮跳过（并短暂延后，避免同一批占满扫描窗口），
    ///       超过 <c>QueueMode:ReceiptTimeoutMinutes</c> 则按当前结果回执，未结束的按失败算；</item>
    /// <item>回执失败按 <c>ReceiptRetrySeconds × 次数</c> 退避重试，达到
    ///       <c>ReceiptMaxAttempts</c> 后置为 <c>Failed</c> 并留日志。</item>
    /// </list>
    /// </summary>
    public sealed class PlatformReceiptJob : CronBackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly DeviceTaskQueue _tasks;
        private readonly Settings _settings;
        private readonly QueueModeOptions _options;
        private readonly ILogger<PlatformReceiptJob> _logger;

        public PlatformReceiptJob(
            DeviceTaskQueue tasks,
            Settings settings,
            QueueModeOptions options,
            IConfiguration configuration,
            ILogger<PlatformReceiptJob> logger)
            : base(configuration, logger, "Crontab:PlatformReceipt", "平台回执")
        {
            _tasks = tasks;
            _settings = settings;
            _options = options;
            _logger = logger;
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
                    _logger.LogInformation(
                        "平台回执已发送：设备 {DeviceSn} 通道 {Channel} 共 {Count} 条（成功 {Succeeded}，失败 {Failed}）",
                        deviceSn,
                        channel,
                        batch.Count,
                        batch.Count(task => task.Status == DeviceTaskStatus.Succeeded),
                        batch.Count(task => task.Status != DeviceTaskStatus.Succeeded));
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
                _logger.LogInformation("平台回执一轮结束：已发送 {Sent} 批，失败 {Failed} 批，等待中 {Waiting} 批", sent, failed, waiting);
            }
        }

        private static bool IsFinished(DeviceTask task)
            => task.Status is DeviceTaskStatus.Succeeded or DeviceTaskStatus.Failed or DeviceTaskStatus.Canceled;

        /// <summary>按通道组装并发送回执；返回 false 表示需要重试。</summary>
        private async Task<(bool Success, string? Error)> SendAsync(
            string deviceSn, string? channel, List<DeviceTask> batch, CancellationToken cancellationToken)
        {
            if (!Enum.TryParse<PlatformSyncChannel>(channel, ignoreCase: true, out var parsed))
            {
                _logger.LogWarning("设备 {DeviceSn} 的回执通道 {Channel} 无法识别，已跳过", deviceSn, channel);
                return (true, null);
            }

            string token = PlatformApiClient.CreateToken(_settings.WebCheckCode1 ?? string.Empty);

            try
            {
                return parsed switch
                {
                    PlatformSyncChannel.PersonNormal => await SendPersonNormalAsync(deviceSn, batch, token),
                    PlatformSyncChannel.PersonAuthRule => await SendAuthPersonAsync(batch, token),
                    PlatformSyncChannel.DoorNormal => await SendDoorNormalAsync(batch, token),
                    PlatformSyncChannel.DoorAuthRule => await SendAuthDoorAsync(deviceSn, batch, token),
                    PlatformSyncChannel.LeaveNormalSync => await SendLeaveNormalAsync(deviceSn, batch, token, reset: false),
                    PlatformSyncChannel.LeaveNormalReset => await SendLeaveNormalAsync(deviceSn, batch, token, reset: true),
                    PlatformSyncChannel.LeaveAuthRule => await SendAuthLeaveAsync(deviceSn, batch, token),
                    _ => (true, null),
                };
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

        /// <summary>普通同步人员：成功 id → ReturnDataUrl；失败列表 → ReturnErrorUrl。</summary>
        private async Task<(bool, string?)> SendPersonNormalAsync(string deviceSn, List<DeviceTask> batch, string token)
        {
            int returnDataType = batch
                .Select(ReadMeta)
                .FirstOrDefault(meta => meta != null)?.ReturnDataType ?? 0;

            var successIds = batch
                .Where(task => task.Status == DeviceTaskStatus.Succeeded)
                .Select(ReadMeta)
                .Where(meta => meta?.DataId != null)
                .Select(meta => meta!.DataId!.Value)
                .Distinct()
                .ToList();

            if (successIds.Count > 0)
            {
                string url = Common.GetReturnUrl(_settings.ReturnDataUrl, deviceSn, string.Join(",", successIds), returnDataType);
                await PlatformApiClient.PutAsync(url, null, token);
            }

            var failures = new List<returnErrorModel>();

            foreach (var task in batch.Where(task => task.Status != DeviceTaskStatus.Succeeded))
            {
                var meta = ReadMeta(task);

                failures.Add(new returnErrorModel
                {
                    DataId = meta?.DataId ?? 0,
                    Err = task.ErrorMessage ?? "设备下发失败",
                    ErrCode = 0,
                });
            }

            if (failures.Count > 0)
            {
                string url = Common.GetReturnUrl(_settings.ReturnErrorUrl, deviceSn, null, returnDataType);
                await PlatformApiClient.PutAsync(url, failures, token);
            }

            return (true, null);
        }

        /// <summary>认证规则人员：List&lt;PutSyncPersonData&gt; → SyncPersonData。</summary>
        private async Task<(bool, string?)> SendAuthPersonAsync(List<DeviceTask> batch, string token)
        {
            var putList = new List<PutSyncPersonData>();

            foreach (var task in batch)
            {
                var meta = ReadMeta(task);
                bool ok = task.Status == DeviceTaskStatus.Succeeded;
                var detail = ReadDetail(task);

                putList.Add(new PutSyncPersonData
                {
                    Id = meta?.PlatformId,
                    State = ok ? 3 : 2,
                    ErrorMessage = ok ? string.Empty : (task.ErrorMessage ?? "设备下发失败"),
                    IssuePersonInfoResult = detail?.IssuePersonInfoResult ?? new IssuePersonInfoResult { Success = ok },
                    IssuePersonCardResult = detail?.IssuePersonCardResult,
                    IssuePersonFaceResult = detail?.IssuePersonFaceResult,
                    SourceId_List = meta?.SourceIdList,
                    SourceId_List1 = meta?.SourceIdList1,
                });
            }

            if (putList.Count == 0)
            {
                return (true, null);
            }

            await PlatformApiClient.PutAsync(_settings.SyncPersonData, putList, token);
            return (true, null);
        }

        /// <summary>普通同步门禁：PutDoorUpdateData → DoorUpdateDataUrl。</summary>
        private async Task<(bool, string?)> SendDoorNormalAsync(List<DeviceTask> batch, string token)
        {
            var successIds = new List<int>();
            var failures = new List<ErrInfo>();

            foreach (var task in batch)
            {
                var meta = ReadMeta(task);
                int dataId = meta?.DataId ?? 0;

                if (task.Status == DeviceTaskStatus.Succeeded)
                {
                    successIds.Add(dataId);
                }
                else
                {
                    failures.Add(new ErrInfo { DataId = dataId, Err = task.ErrorMessage ?? "设备下发失败" });
                }
            }

            var report = new PutDoorUpdateData
            {
                SuccessDataIds = successIds,
                FailureData = failures,
            };

            await PlatformApiClient.PutAsync(_settings.DoorUpdateDataUrl, report, token);
            return (true, null);
        }

        /// <summary>认证规则门禁：List&lt;PutSyncDoorData&gt; → SyncDoorData。</summary>
        private async Task<(bool, string?)> SendAuthDoorAsync(string deviceSn, List<DeviceTask> batch, string token)
        {
            var list = new List<PutSyncDoorData>();

            foreach (var task in batch)
            {
                var meta = ReadMeta(task);
                bool ok = task.Status == DeviceTaskStatus.Succeeded;

                list.Add(new PutSyncDoorData
                {
                    Id = meta?.PlatformId ?? Guid.Empty,
                    State = ok ? 3 : 2,
                    ErrorNumber = ok ? 1 : 0,
                    ErrorMessage = ok ? string.Empty : (task.ErrorMessage ?? "设备下发失败"),
                    ErrorTime = ok ? null : task.FinishedAt ?? DateTime.Now,
                });
            }

            if (list.Count == 0)
            {
                return (true, null);
            }

            string url = Common.GetUrl(_settings.SyncDoorData, deviceSn);
            await PlatformApiClient.PutAsync(url, list, token);
            return (true, null);
        }

        /// <summary>普通同步请假：成功 id（Guid）列表 → UpdateLeave / UpdateReset（失败项平台会重发）。</summary>
        private async Task<(bool, string?)> SendLeaveNormalAsync(
            string deviceSn, List<DeviceTask> batch, string token, bool reset)
        {
            var ids = batch
                .Where(task => task.Status == DeviceTaskStatus.Succeeded)
                .Select(ReadMeta)
                .Where(meta => meta?.PlatformId is { } id && id != Guid.Empty)
                .Select(meta => meta!.PlatformId!.Value)
                .Distinct()
                .ToList();

            if (ids.Count == 0)
            {
                return (true, null);
            }

            string url = Common.GetUrl(reset ? _settings.UpdateReset : _settings.UpdateLeave, deviceSn);
            await PlatformApiClient.PutAsync(url, ids, token);
            return (true, null);
        }

        /// <summary>认证规则请假：List&lt;PutSyncLeaveData&gt; → AuthRuleUpdateLeaveUrl。</summary>
        private async Task<(bool, string?)> SendAuthLeaveAsync(string deviceSn, List<DeviceTask> batch, string token)
        {
            var list = new List<PutSyncLeaveData>();

            foreach (var task in batch)
            {
                var meta = ReadMeta(task);
                bool ok = task.Status == DeviceTaskStatus.Succeeded;

                list.Add(new PutSyncLeaveData
                {
                    Id = meta?.PlatformId,
                    State = ok ? 3 : 2,
                    ErrorMessage = ok ? string.Empty : (task.ErrorMessage ?? "设备下发失败"),
                    ErrorNumber = ok ? 0 : 1,
                    ErrorTime = ok ? null : task.FinishedAt ?? DateTime.Now,
                });
            }

            if (list.Count == 0)
            {
                return (true, null);
            }

            string url = Common.GetUrl(_settings.AuthRuleUpdateLeaveUrl, deviceSn);
            await PlatformApiClient.PutAsync(url, list, token);
            return (true, null);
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

        private static OperationMachineResult? ReadDetail(DeviceTask task)
        {
            if (string.IsNullOrWhiteSpace(task.ResultJson))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<OperationMachineResult>(task.ResultJson, JsonOptions);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
