using DahuaMachineDocking.Sdk.DeviceOps;

namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>
    /// 平台同步通用编排：按适配器给出的概览与步骤，依次拉取变更、调用设备门面执行、回执平台。
    ///
    /// <para>
    /// 不感知任何具体平台的 URL/鉴权/报文模型；队列模式开启时把命令入队，整批由回执任务回传。
    /// </para>
    /// </summary>
    public sealed class PlatformSyncOrchestrator
    {
        private readonly IPlatformIntegration _platform;
        private readonly PlatformCommandApplier _applier;
        private readonly IPlatformSyncQueue _queue;
        private readonly IDeviceOperations _operations;
        private readonly IPlatformPolicy _policy;

        public PlatformSyncOrchestrator(
            IPlatformIntegration platform,
            PlatformCommandApplier applier,
            IPlatformSyncQueue queue,
            IDeviceOperations operations,
            IPlatformPolicy policy)
        {
            _platform = platform;
            _applier = applier;
            _queue = queue;
            _operations = operations;
            _policy = policy;
        }

        /// <summary>对单台设备执行一轮平台同步</summary>
        public async Task SyncDeviceAsync(DeviceConnection machine, CancellationToken cancellationToken = default)
        {
            if (machine == null)
            {
                return;
            }

            var overview = await _platform.GetOverviewAsync(machine.MachineSN, cancellationToken);
            if (overview == null)
            {
                return;
            }

            if (overview.NeedInit)
            {
                var initResult = await _operations.InitAsync(machine, cancellationToken);
                if (!initResult.Success)
                {
                    return;
                }

                await _platform.ReportInitAsync(machine.MachineSN, cancellationToken);
            }

            foreach (var step in overview.Steps)
            {
                cancellationToken.ThrowIfCancellationRequested();

                switch (step)
                {
                    case PlatformSyncStep.Person:
                        await SyncPersonsAsync(machine, overview, cancellationToken);
                        break;
                    case PlatformSyncStep.Door:
                        await SyncDoorsAsync(machine, overview, cancellationToken);
                        break;
                    case PlatformSyncStep.LeaveSync:
                        await SyncLeavesAsync(machine, overview, reset: false, cancellationToken);
                        break;
                    case PlatformSyncStep.LeaveReset:
                        await SyncLeavesAsync(machine, overview, reset: true, cancellationToken);
                        break;
                    case PlatformSyncStep.AcsEvent:
                        await SyncAcsEventAsync(machine, cancellationToken);
                        break;
                }
            }
        }

        private async Task SyncPersonsAsync(
            DeviceConnection machine, PlatformSyncOverview overview, CancellationToken ct)
        {
            // 按类别流式拉取：每拉一批即执行 + 回执 + Delay(5s)，恢复原 SortOperationAsync 的类别粒度
            await foreach (var batch in _platform.PullPersonChangesAsync(machine.MachineSN, overview, ct))
            {
                if (batch.Commands.Count == 0)
                {
                    continue;
                }

                // 类别边界检查（原实现只在每类开始前检查一次）
                ct.ThrowIfCancellationRequested();

                if (_queue.Enabled)
                {
                    // 每批一个 batchId（原实现每类一个批次）
                    await EnqueuePersonsAsync(machine, batch.Commands, ct);
                }
                else
                {
                    var results = new List<PersonSyncResult>(batch.Commands.Count);
                    foreach (var cmd in batch.Commands)
                    {
                        results.Add(await _applier.ApplyPersonAsync(machine, cmd, ct));
                    }

                    await _platform.ReportPersonsAsync(machine.MachineSN, results, ct);
                }

                // 每类回执后的平台节奏等待（由适配器策略决定，如 KR 为 5 秒，不可取消）
                if (_policy.PersonBatchDelay > TimeSpan.Zero)
                {
                    await Task.Delay(_policy.PersonBatchDelay);
                }
            }
        }

        private async Task EnqueuePersonsAsync(
            DeviceConnection machine, IReadOnlyList<PersonSyncCommand> commands, CancellationToken ct)
        {
            string batchId = _queue.NewBatchId();
            var failures = new List<PersonSyncResult>();

            foreach (var cmd in commands)
            {
                if (cmd.AuthRuleProfile && cmd.Operation == PersonSyncOperation.Unknown)
                {
                    LogHelper.Platform.Warn($"设备{machine.MachineSN} 认证规则人员操作类型无效（Method={cmd.RawMethod}），已跳过");
                    continue;
                }

                if (await _queue.TryEnqueuePersonAsync(machine, cmd, batchId, ct))
                {
                    continue;
                }

                failures.Add(new PersonSyncResult
                {
                    PlatformKey = cmd.PlatformKey,
                    Operation = cmd.Operation,
                    RawMethod = cmd.RawMethod,
                    AuthRuleProfile = cmd.AuthRuleProfile,
                    PersonType = cmd.PersonType,
                    Success = false,
                    ErrorMessage = "加入下发队列失败",
                    Issues = [new PersonSyncIssue { Message = "加入下发队列失败", ErrorCode = 0 }],
                    SourceIdList = cmd.SourceIdList,
                    SourceIdList1 = cmd.SourceIdList1,
                });
            }

            if (failures.Count > 0)
            {
                await _platform.ReportPersonsAsync(machine.MachineSN, failures, ct);
            }
        }

        private async Task SyncDoorsAsync(
            DeviceConnection machine, PlatformSyncOverview overview, CancellationToken ct)
        {
            var commands = await _platform.PullDoorChangesAsync(machine.MachineSN, overview, ct);
            if (commands.Count == 0)
            {
                return;
            }

            if (_queue.Enabled)
            {
                await EnqueueDoorsAsync(machine, commands, ct);
                return;
            }

            var results = new List<DoorSyncResult>(commands.Count);
            foreach (var cmd in commands)
            {
                results.Add(await _applier.ApplyDoorAsync(machine, cmd, ct));
            }

            await _platform.ReportDoorsAsync(machine.MachineSN, results, ct);
        }

        private async Task EnqueueDoorsAsync(
            DeviceConnection machine, IReadOnlyList<DoorSyncCommand> commands, CancellationToken ct)
        {
            string batchId = _queue.NewBatchId();
            var failures = new List<DoorSyncResult>();

            foreach (var cmd in commands)
            {

                if (cmd.Operation is not (1 or 2 or 3))
                {
                    failures.Add(new DoorSyncResult
                    {
                        PlatformKey = cmd.PlatformKey,
                        Operation = cmd.Operation,
                        AuthRuleProfile = cmd.AuthRuleProfile,
                        Success = false,
                        FailureKind = DoorSyncFailureKind.InvalidOperation,
                        ErrorMessage = $"不支持的操作类型：{cmd.Operation}",
                    });
                    continue;
                }

                if (!await _queue.TryEnqueueDoorAsync(machine, cmd, batchId, ct))
                {
                    failures.Add(new DoorSyncResult
                    {
                        PlatformKey = cmd.PlatformKey,
                        Operation = cmd.Operation,
                        AuthRuleProfile = cmd.AuthRuleProfile,
                        Success = false,
                        FailureKind = DoorSyncFailureKind.EnqueueFailed,
                        ErrorMessage = "加入下发队列失败",
                    });
                }
            }

            if (failures.Count > 0)
            {
                await _platform.ReportDoorsAsync(machine.MachineSN, failures, ct);
            }
        }

        private async Task SyncLeavesAsync(
            DeviceConnection machine, PlatformSyncOverview overview, bool reset, CancellationToken ct)
        {
            var commands = await _platform.PullLeaveChangesAsync(machine.MachineSN, reset, overview, ct);
            if (commands.Count == 0)
            {
                return;
            }

            if (_queue.Enabled)
            {
                await EnqueueLeavesAsync(machine, commands, reset, ct);
                return;
            }

            var results = new List<LeaveSyncResult>(commands.Count);
            foreach (var cmd in commands)
            {
                results.Add(await _applier.ApplyLeaveAsync(machine, cmd, ct));
            }

            await _platform.ReportLeavesAsync(machine.MachineSN, reset, results, ct);
        }

        private async Task EnqueueLeavesAsync(
            DeviceConnection machine, IReadOnlyList<LeaveSyncCommand> commands, bool reset, CancellationToken ct)
        {
            string batchId = _queue.NewBatchId();

            foreach (var cmd in commands)
            {

                if (await _queue.TryEnqueueLeaveAsync(machine, cmd, batchId, ct))
                {
                    continue;
                }

                string prefix = _policy.TryToDeviceUserPrefix(cmd.PersonType);
                string userId = $"{prefix}{cmd.PersonId}-{machine.MachineSN}";
                string scope = cmd.AuthRuleProfile ? "认证规则" : string.Empty;
                string action = reset ? "请假恢复" : "请假";

                // 既有语义：请假入队失败只记日志，不立即回执失败
                LogHelper.Platform.Warn($"设备{machine.MachineSN} {scope}{action}入队失败：{userId}（平台数据 {cmd.PlatformKey}）");
            }
        }

        private async Task SyncAcsEventAsync(DeviceConnection machine, CancellationToken ct)
        {
            try
            {
                var query = await _platform.PullAcsEventQueryAsync(machine.MachineSN, ct);
                if (query == null)
                {
                    return;
                }

                var recordsResult = await _operations.QueryDoorRecordsAsync(machine, query.StartTime, query.EndTime, ct);
                var records = recordsResult.Success ? recordsResult.Data : null;

                bool hasRecords = records != null && records.Count > 0;
                string json = hasRecords ? JsonHepler.ToJson(records) : string.Empty;

                await _platform.ReportAcsEventAsync(machine.MachineSN, query, json, hasRecords, ct);
            }
            catch (Exception)
            {
                // 与既有实现一致：事件补传失败静默忽略（不影响本轮其余同步）
            }
        }
    }
}
