namespace DahuaMachineDocking.Repository.Models
{
    /// <summary>
    /// 入队成功后立即返回的任务凭据
    /// </summary>
    public class EnqueueTaskResult
    {
        /// <summary>任务标识</summary>
        public string TaskId { get; set; } = string.Empty;

        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>任务类型</summary>
        public Entities.DeviceTaskType TaskType { get; set; }

        /// <summary>任务当前状态（入队后通常是 Pending）</summary>
        public Entities.DeviceTaskStatus Status { get; set; }

        /// <summary>任务详情查询地址</summary>
        public string DetailUrl { get; set; } = string.Empty;
    }

    /// <summary>
    /// 任务分页结果
    /// </summary>
    public class DeviceTaskPageResult
    {
        /// <summary>符合条件总数</summary>
        public long Total { get; set; }

        /// <summary>页码（从 1 开始）</summary>
        public int PageIndex { get; set; }

        /// <summary>每页条数</summary>
        public int PageSize { get; set; }

        /// <summary>当前页数据（最新在前）</summary>
        public List<Entities.DeviceTask> Items { get; set; } = new();
    }

    /// <summary>
    /// 任务统计结果
    /// </summary>
    public class TaskStatisticsModel
    {
        /// <summary>任务总数</summary>
        public int Total { get; set; }

        /// <summary>待执行数量</summary>
        public int Pending { get; set; }

        /// <summary>执行中数量</summary>
        public int Running { get; set; }

        /// <summary>执行成功数量</summary>
        public int Succeeded { get; set; }

        /// <summary>执行失败数量</summary>
        public int Failed { get; set; }

        /// <summary>已取消数量</summary>
        public int Canceled { get; set; }

        /// <summary>任务表保留上限（超出后清理最旧的已结束任务）</summary>
        public int MaxRetained { get; set; }

        /// <summary>待回执数量（队列模式：任务已结束，结果还没回传平台）</summary>
        public int ReceiptPending { get; set; }

        /// <summary>回执失败数量（重试次数用尽，需要人工介入）</summary>
        public int ReceiptFailed { get; set; }
    }
}
