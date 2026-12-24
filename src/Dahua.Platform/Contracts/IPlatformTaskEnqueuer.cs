using DahuaMachineDocking.Repository.Entities;
namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>
    /// 平台同步入队抽象：平台层只负责"把命令转成任务描述"，实际持久化由宿主的任务队列实现。
    /// 切断平台层对宿主 DeviceTaskQueue / EF Core 的直接依赖。
    /// </summary>
    public interface IPlatformTaskEnqueuer
    {
        /// <summary>队列模式是否启用。</summary>
        bool Enabled { get; }

        /// <summary>生成一个回执批次 ID。</summary>
        string NewBatchId();

        /// <summary>
        /// 入队一条平台同步任务。
        /// </summary>
        /// <returns>是否入队成功。</returns>
        Task<bool> TryEnqueueAsync(
            string deviceSn,
            DeviceTaskType taskType,
            object payload,
            string source,
            string description,
            PlatformReceiptMeta receipt,
            string batchId,
            CancellationToken cancellationToken = default);
    }
}
