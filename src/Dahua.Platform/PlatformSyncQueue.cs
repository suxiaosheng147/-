using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services.Platform
{
    /// <summary>
    /// 队列模式入队封装：把统一同步命令转成入队请求（平台无关），
    /// 实际持久化由宿主的 <see cref="IPlatformTaskEnqueuer"/> 实现，并带上回执元数据。
    /// </summary>
    public sealed class PlatformSyncQueue : IPlatformSyncQueue
    {
        private readonly IPlatformTaskEnqueuer _enqueuer;
        private readonly IPlatformIntegration _platform;
        private readonly ILogger<PlatformSyncQueue> _logger;

        public PlatformSyncQueue(
            IPlatformTaskEnqueuer enqueuer,
            IPlatformIntegration platform,
            ILogger<PlatformSyncQueue> logger)
        {
            _enqueuer = enqueuer;
            _platform = platform;
            _logger = logger;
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
            var receipt = new PlatformReceiptMeta
            {
                ProviderId = _platform.ProviderId,
                Channel = authRule ? PlatformSyncChannel.PersonAuthRule : PlatformSyncChannel.PersonNormal,
                DataId = authRule ? null : ParseInt(command.PlatformKey),
                PlatformId = authRule ? ParseGuid(command.PlatformKey) : null,
                ReturnDataType = authRule ? 0 : DataTypeOf(command.PersonType),
                SourceIdList = command.SourceIdList,
                SourceIdList1 = command.SourceIdList1,
                PersonType = command.PersonType,
            };

            string description = authRule
                ? $"平台同步·认证规则人员 {command.PersonType}{command.PersonId}"
                : $"平台同步·{Describe(command.Operation)}人员 {KrPlatformPolicy.TryToDeviceUserPrefix(command.PersonType)}{command.PersonId}";

            return EnqueueAsync(
                machine,
                authRule ? DeviceTaskType.PlatformAuthPersonSync : DeviceTaskType.PlatformPersonSync,
                new PlatformSyncTaskPayload { ProviderId = _platform.ProviderId, Person = command },
                receipt,
                batchId,
                description,
                cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> TryEnqueueDoorAsync(
            DeviceConnection machine, DoorSyncCommand command, string batchId, CancellationToken cancellationToken = default)
        {
            bool authRule = command.AuthRuleProfile;
            var receipt = new PlatformReceiptMeta
            {
                ProviderId = _platform.ProviderId,
                Channel = authRule ? PlatformSyncChannel.DoorAuthRule : PlatformSyncChannel.DoorNormal,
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
                cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> TryEnqueueLeaveAsync(
            DeviceConnection machine, LeaveSyncCommand command, string batchId, CancellationToken cancellationToken = default)
        {
            bool authRule = command.AuthRuleProfile;
            var channel = authRule
                ? PlatformSyncChannel.LeaveAuthRule
                : command.Reset
                    ? PlatformSyncChannel.LeaveNormalReset
                    : PlatformSyncChannel.LeaveNormalSync;

            var receipt = new PlatformReceiptMeta
            {
                ProviderId = _platform.ProviderId,
                Channel = channel,
                PlatformId = ParseGuid(command.PlatformKey),
            };

            string userId = $"{KrPlatformPolicy.TryToDeviceUserPrefix(command.PersonType)}{command.PersonId}-{machine.MachineSN}";
            string description = $"平台同步·{(command.Reset ? "请假恢复" : "请假")} {userId}";

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformLeaveSync,
                new PlatformSyncTaskPayload { ProviderId = _platform.ProviderId, Leave = command },
                receipt,
                batchId,
                description,
                cancellationToken);
        }

        private async Task<bool> EnqueueAsync(
            DeviceConnection machine,
            DeviceTaskType type,
            object payload,
            PlatformReceiptMeta receipt,
            string batchId,
            string description,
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
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 入队失败不算任务失败：调用方会按原失败路径立即回执，平台侧可见
                _logger.LogWarning(ex, "设备 {DeviceSn} 平台同步操作入队失败：{Description}", machine.MachineSN, description);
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
