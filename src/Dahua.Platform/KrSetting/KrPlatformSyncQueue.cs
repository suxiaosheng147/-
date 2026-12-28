using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Sdk.DeviceOps;

namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 队列模式入队封装：把统一同步命令转成 KR 专属回执元数据并登记回执。
    /// 实际持久化由宿主的 <see cref="IPlatformTaskEnqueuer"/> 实现。
    /// </summary>
    public sealed class KrPlatformSyncQueue : IPlatformSyncQueue
    {
        private readonly KrPlatformTaskEnqueuer _enqueuer;
        private readonly IPlatformIntegration _platform;
        private readonly IPlatformPolicy _policy;

        public KrPlatformSyncQueue(
            KrPlatformTaskEnqueuer enqueuer,
            IPlatformIntegration platform,
            IPlatformPolicy policy)
        {
            _enqueuer = enqueuer;
            _platform = platform;
            _policy = policy;
        }

        /// <inheritdoc />
        public bool Enabled => _enqueuer.Enabled;

        /// <inheritdoc />
        public string NewBatchId() => _enqueuer.NewBatchId();

        /// <inheritdoc />
        public Task<bool> TryEnqueuePersonAsync(
            DeviceConnection machine, PersonSyncCommand command, string batchId, CancellationToken cancellationToken = default)
        {
            bool authRule = command.AuthRuleProfile;
            var receipt = new KrReceiptMeta
            {
                ProviderId = _platform.ProviderId,
                Channel = authRule ? KrSyncChannel.PersonAuthRule : KrSyncChannel.PersonNormal,
                DataId = authRule ? null : ParseInt(command.PlatformKey),
                PlatformId = authRule ? ParseGuid(command.PlatformKey) : null,
                ReturnDataType = authRule ? 0 : DataTypeOf(command.PersonType),
                SourceIdList = command.SourceIdList,
                SourceIdList1 = command.SourceIdList1,
                PersonType = command.PersonType,
            };

            string description = authRule
                ? $"平台同步·认证规则人员 {command.PersonType}{command.PersonId}"
                : $"平台同步·{Describe(command.Operation)}人员 {_policy.TryToDeviceUserPrefix(command.PersonType)}{command.PersonId}";

            return EnqueueAsync(
                machine,
                authRule ? DeviceTaskType.PlatformAuthPersonSync : DeviceTaskType.PlatformPersonSync,
                new PlatformSyncTaskPayload { ProviderId = _platform.ProviderId, Person = command },
                receipt,
                batchId,
                description,
                KrCommandDedup.BuildPersonFingerprint(command),
                cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> TryEnqueueDoorAsync(
            DeviceConnection machine, DoorSyncCommand command, string batchId, CancellationToken cancellationToken = default)
        {
            bool authRule = command.AuthRuleProfile;
            var receipt = new KrReceiptMeta
            {
                ProviderId = _platform.ProviderId,
                Channel = authRule ? KrSyncChannel.DoorAuthRule : KrSyncChannel.DoorNormal,
                DataId = authRule ? null : ParseInt(command.PlatformKey),
                PlatformId = authRule ? ParseGuid(command.PlatformKey) : null,
            };

            string description = authRule
                ? $"平台同步·认证规则门禁 {command.GroupCode}"
                : $"平台同步·门禁 {command.PlatformKey}（组 {command.GroupCode}）";

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformDoorSync,
                new PlatformSyncTaskPayload { ProviderId = _platform.ProviderId, Door = command },
                receipt,
                batchId,
                description,
                KrCommandDedup.BuildDoorFingerprint(command),
                cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> TryEnqueueLeaveAsync(
            DeviceConnection machine, LeaveSyncCommand command, string batchId, CancellationToken cancellationToken = default)
        {
            bool authRule = command.AuthRuleProfile;
            var channel = authRule
                ? KrSyncChannel.LeaveAuthRule
                : command.Reset
                    ? KrSyncChannel.LeaveNormalReset
                    : KrSyncChannel.LeaveNormalSync;

            var receipt = new KrReceiptMeta
            {
                ProviderId = _platform.ProviderId,
                Channel = channel,
                PlatformId = ParseGuid(command.PlatformKey),
            };

            string userId = $"{_policy.TryToDeviceUserPrefix(command.PersonType)}{command.PersonId}-{machine.MachineSN}";
            string description = $"平台同步·{(command.Reset ? "请假恢复" : "请假")} {userId}";

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformLeaveSync,
                new PlatformSyncTaskPayload { ProviderId = _platform.ProviderId, Leave = command },
                receipt,
                batchId,
                description,
                KrCommandDedup.BuildLeaveFingerprint(command),
                cancellationToken);
        }

        private async Task<bool> EnqueueAsync(
            DeviceConnection machine,
            DeviceTaskType type,
            object payload,
            KrReceiptMeta receipt,
            string batchId,
            string description,
            string? dedupKey,
            CancellationToken cancellationToken)
        {
            if (!Enabled || machine == null || string.IsNullOrWhiteSpace(machine.MachineSN))
            {
                return false;
            }

            try
            {
                return await _enqueuer.TryEnqueueAsync(
                    machine.MachineSN,
                    type,
                    payload,
                    "platform-sync",
                    description,
                    receipt,
                    batchId,
                    KrCommandDedup.WithDevice(machine.MachineSN, dedupKey),
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 入队失败不算任务失败：调用方会按原失败路径立即回执，平台侧可见
                LogHelper.Platform.Warn($"设备 {machine.MachineSN} 平台同步操作入队失败（{description}）：{ex.Message}");
                return false;
            }
        }

        private static int ParseInt(string? key)
            => int.TryParse(key, out var value) ? value : 0;

        private static Guid? ParseGuid(string? key)
            => Guid.TryParse(key, out var value) ? value : null;

        private static int DataTypeOf(string? personType) => personType switch
        {
            "01" => 3,
            "02" => 4,
            "03" => 8,
            _ => 0,
        };

        private static string Describe(PersonSyncOperation operation) => operation switch
        {
            PersonSyncOperation.Delete => "删除",
            PersonSyncOperation.Update => "修改",
            _ => "新增",
        };
    }
}
