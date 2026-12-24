using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Models;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 设备消息任务库仓储契约：仅负责持久化、查询、批量状态更新与建表补列。
    /// </summary>
    public interface IDeviceTaskRepository
    {
        /// <summary>建表 + 老库补列（幂等）。</summary>
        Task EnsureSchemaAsync(CancellationToken ct = default);

        /// <summary>新增任务。</summary>
        Task InsertAsync(DeviceTask task, CancellationToken ct = default);

        /// <summary>按任务标识取任务详情。</summary>
        Task<DeviceTask?> GetAsync(string? taskId, CancellationToken ct = default);

        /// <summary>查询任务列表（按入队时间倒序）。</summary>
        Task<List<DeviceTask>> QueryAsync(
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            int take = 50,
            CancellationToken ct = default);

        /// <summary>分页查询任务。</summary>
        Task<DeviceTaskPageResult> QueryPagedAsync(
            int pageIndex,
            int pageSize,
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            CancellationToken ct = default);

        /// <summary>按任务标识更新任务（加载 → 修改 → 保存）。</summary>
        Task UpdateAsync(string taskId, Action<DeviceTask> mutate, CancellationToken ct = default);

        /// <summary>取待回执的任务（队列模式）：已到重试时间、按入队时间升序。</summary>
        Task<List<DeviceTask>> QueryReceiptPendingAsync(int take, CancellationToken ct = default);

        /// <summary>取指定回执批次的全部任务。</summary>
        Task<List<DeviceTask>> QueryReceiptByBatchAsync(string? batchId, CancellationToken ct = default);

        /// <summary>批量更新回执状态。</summary>
        Task UpdateReceiptAsync(
            IReadOnlyCollection<string> taskIds,
            string state,
            bool incrementAttempts = false,
            DateTime? nextAttemptAt = null,
            CancellationToken ct = default);

        /// <summary>把回执失败的任务重置为待回执（人工重发），返回重置条数。</summary>
        Task<int> ResetReceiptFailedAsync(int take = 500, CancellationToken ct = default);

        /// <summary>
        /// 修改失败 / 已取消任务为 Pending 准备重新排队；返回是否能重新执行。
        /// </summary>
        Task<bool> TryResetForRetryAsync(string taskId, CancellationToken ct = default);

        /// <summary>取消一个尚未执行（Pending）的任务。</summary>
        Task<bool> CancelAsync(string taskId, CancellationToken ct = default);

        /// <summary>
        /// 设备掉线时处理未完成任务：未超过 MaxAttempts 的延后重试，超限才置为失败。
        /// 返回需要延后投递的任务标识与延迟时长，以及受影响任务总数。
        /// </summary>
        Task<(List<string> DeferredTaskIds, TimeSpan Delay, int Total)> FailUnfinishedByDeviceAsync(
            string deviceSn,
            string reason,
            int offlineRetrySeconds,
            CancellationToken ct = default);

        /// <summary>任务统计（不含 MaxRetained，由调用方填充配置值）。</summary>
        Task<TaskStatisticsModel> QueryStatisticsAsync(CancellationToken ct = default);

        /// <summary>应用重启时取未执行完（Pending / Running）的任务并把 Running 重置为 Pending。</summary>
        Task<List<DeviceTask>> ResetUnfinishedAsync(CancellationToken ct = default);

        /// <summary>清理已结束任务：先按保留天数，再按条数上限兜底（待回执任务不参与清理）。</summary>
        Task TrimAsync(
            int completedRetentionDays,
            int maxRetained,
            CancellationToken ct = default);
    }
}
