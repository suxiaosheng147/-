using DahuaMachineDocking.WebApi.DeviceOps;
namespace DahuaMachineDocking.WebApi.Services.Platform
{
    /// <summary>
    /// 队列模式入队抽象（平台无关）：把同步命令转成后台任务，入队成功由回执任务统一回传平台
    /// </summary>
    public interface IPlatformSyncQueue
    {
        /// <summary>队列模式是否启用</summary>
        bool Enabled { get; }

        /// <summary>新开一个回执批次</summary>
        string NewBatchId();

        /// <summary>入队人员同步命令</summary>
        Task<bool> TryEnqueuePersonAsync(
            DeviceConnection machine, PersonSyncCommand command, string batchId, CancellationToken cancellationToken = default);

        /// <summary>入队门禁同步命令</summary>
        Task<bool> TryEnqueueDoorAsync(
            DeviceConnection machine, DoorSyncCommand command, string batchId, CancellationToken cancellationToken = default);

        /// <summary>入队请假/请假恢复同步命令</summary>
        Task<bool> TryEnqueueLeaveAsync(
            DeviceConnection machine, LeaveSyncCommand command, string batchId, CancellationToken cancellationToken = default);
    }
}
