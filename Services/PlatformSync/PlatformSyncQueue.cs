using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services.PlatformSync
{
    /// <summary>
    /// 队列模式入队封装：把 <c>SyncInformation</c> / <c>SyncAuthRuleInformation</c> 里的设备写操作
    /// 转成 <see cref="DeviceTaskQueue"/> 任务，并带上"整批结束后回传平台"所需的回执元数据。
    ///
    /// <para>
    /// 设计要点：
    /// <list type="number">
    /// <item>入队成功即视为"已受理"，同步线程不再调 SDK、也不立即回传成功；</item>
    /// <item>入队失败返回 <c>false</c>，调用方按原来的失败路径<b>立即回执失败</b>，平台不会卡住；</item>
    /// <item>同一轮平台拉取共用 <c>batchId</c>，回执任务靠它判断"整批是否都已结束"。</item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class PlatformSyncQueue
    {
        /// <summary>任务来源标识（用于区分接口直调任务）。</summary>
        public const string Source = "platform-sync";

        private readonly DeviceTaskQueue _tasks;
        private readonly QueueModeOptions _options;
        private readonly ILogger<PlatformSyncQueue> _logger;

        public PlatformSyncQueue(
            DeviceTaskQueue tasks,
            QueueModeOptions options,
            ILogger<PlatformSyncQueue> logger)
        {
            _tasks = tasks;
            _options = options;
            _logger = logger;
        }

        /// <summary>队列模式是否启用。</summary>
        public bool Enabled => _options.Enabled;

        /// <summary>新开一个回执批次（一轮平台拉取 = 一个批次）。</summary>
        public static string NewBatchId() => Guid.NewGuid().ToString("N");

        /// <summary>普通同步人员：增 / 改 / 删。</summary>
        public Task<bool> TryEnqueuePersonAsync(
            im_machine machine,
            string prefix,
            PersonData person,
            PersonMethod method,
            int returnDataType,
            string batchId,
            CancellationToken cancellationToken = default)
        {
            var receipt = new PlatformReceiptMeta
            {
                Channel = PlatformSyncChannel.PersonNormal,
                DataId = person.DataId,
                ReturnDataType = returnDataType,
            };

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformPersonSync,
                new PlatformPersonPayload { Prefix = prefix, Person = person, Method = method },
                receipt,
                batchId,
                $"平台同步·{Describe(method)}人员 {prefix}{person.PersonId}",
                cancellationToken);
        }

        /// <summary>认证规则人员：增 / 改 / 删。</summary>
        public Task<bool> TryEnqueueAuthPersonAsync(
            im_machine machine,
            SyncPersonDataPage person,
            string batchId,
            CancellationToken cancellationToken = default)
        {
            var receipt = new PlatformReceiptMeta
            {
                Channel = PlatformSyncChannel.PersonAuthRule,
                PlatformId = person.Id,
                SourceIdList = person.SourceId_List,
                SourceIdList1 = person.SourceId_List1,
                PersonType = person.PersonType,
            };

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformAuthPersonSync,
                new PlatformAuthPersonPayload { Person = person },
                receipt,
                batchId,
                $"平台同步·认证规则人员 {person.PersonType}{person.PersonId}",
                cancellationToken);
        }

        /// <summary>普通同步门禁。</summary>
        public Task<bool> TryEnqueueDoorAsync(
            im_machine machine,
            DoorData door,
            string batchId,
            CancellationToken cancellationToken = default)
        {
            var receipt = new PlatformReceiptMeta
            {
                Channel = PlatformSyncChannel.DoorNormal,
                DataId = door.dataId,
            };

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformDoorSync,
                new PlatformDoorPayload { AuthRule = false, Door = door },
                receipt,
                batchId,
                $"平台同步·门禁 {door.dataId}（组 {door.groupID}）",
                cancellationToken);
        }

        /// <summary>认证规则门禁。</summary>
        public Task<bool> TryEnqueueAuthDoorAsync(
            im_machine machine,
            AuthRuleDoorData door,
            string batchId,
            CancellationToken cancellationToken = default)
        {
            var receipt = new PlatformReceiptMeta
            {
                Channel = PlatformSyncChannel.DoorAuthRule,
                PlatformId = door.Id,
            };

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformDoorSync,
                new PlatformDoorPayload { AuthRule = true, AuthRuleDoor = door },
                receipt,
                batchId,
                $"平台同步·认证规则门禁 {door.Code}",
                cancellationToken);
        }

        /// <summary>请假（设置 / 恢复；普通同步与认证规则共用）。</summary>
        public Task<bool> TryEnqueueLeaveAsync(
            im_machine machine,
            Person person,
            string userId,
            bool authRule,
            bool reset,
            Guid? platformId,
            string batchId,
            CancellationToken cancellationToken = default)
        {
            var channel = authRule
                ? PlatformSyncChannel.LeaveAuthRule
                : reset
                    ? PlatformSyncChannel.LeaveNormalReset
                    : PlatformSyncChannel.LeaveNormalSync;

            var receipt = new PlatformReceiptMeta
            {
                Channel = channel,
                PlatformId = platformId,
            };

            return EnqueueAsync(
                machine,
                DeviceTaskType.PlatformLeaveSync,
                new PlatformLeavePayload { AuthRule = authRule, Reset = reset, Person = person, UserId = userId },
                receipt,
                batchId,
                $"平台同步·{(reset ? "请假恢复" : "请假")} {userId}",
                cancellationToken);
        }

        private async Task<bool> EnqueueAsync(
            im_machine machine,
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
                await _tasks.EnqueueAsync(
                    type,
                    machine.MachineSN,
                    payload,
                    cancellationToken,
                    Source,
                    description,
                    receipt,
                    batchId);

                return true;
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

        private static string Describe(PersonMethod method) => method switch
        {
            PersonMethod.Delete => "删除",
            PersonMethod.Update => "修改",
            _ => "新增",
        };
    }

    /// <summary>
    /// <see cref="PlatformSyncQueue"/> 的静态访问点。
    ///
    /// <para>
    /// <c>SyncInformation</c> / <c>SyncAuthRuleInformation</c> 是静态类（被历史代码静态调用），
    /// 拿不到 DI；这里在启动时注入一次实例，供它们判断"是否走队列"并入队。
    /// 未初始化（例如单元测试或异常启动路径）时按<b>关闭</b>处理，行为回到直发模式。
    /// </para>
    /// </summary>
    public static class PlatformSyncQueueProvider
    {
        private static PlatformSyncQueue? _current;

        /// <summary>启动时注入实例（幂等）。</summary>
        public static void Initialize(PlatformSyncQueue queue) => _current = queue;

        /// <summary>当前实例（未初始化时为 null）。</summary>
        public static PlatformSyncQueue? Current => _current;

        /// <summary>队列模式是否启用（未初始化 = 关闭）。</summary>
        public static bool Enabled => _current?.Enabled == true;
    }
}
