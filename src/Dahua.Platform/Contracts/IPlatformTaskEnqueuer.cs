using DahuaMachineDocking.Repository.Entities;
namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>
    /// 平台同步入队抽象：平台层只负责"把命令转成任务描述"，实际持久化由宿主的通用任务队列实现。
    /// 平台专有回执信息不进入本接口，由各平台自行登记。
    /// </summary>
    public interface IPlatformTaskEnqueuer
    {
        /// <summary>队列模式是否启用。</summary>
        bool Enabled { get; }

        /// <summary>生成一个同步批次 ID。</summary>
        string NewBatchId();

        /// <summary>
        /// 入队一条平台同步任务。
        /// </summary>
        /// <returns>任务标识；入队失败返回 <c>null</c>。</returns>
        Task<string?> TryEnqueueAsync(
            string deviceSn,
            DeviceTaskType taskType,
            object payload,
            string source,
            string description,
            string? taskId = null,
            CancellationToken cancellationToken = default);
    }
}
