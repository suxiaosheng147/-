using DahuaMachineDocking.WebApi.Models.EventStore;

namespace DahuaMachineDocking.WebApi.Models.EventStore
{
    /// <summary>事件查询的返回体：当前页 + 总数。</summary>
    public sealed class AcsEventQueryResult
    {
        /// <summary>符合条件的事件总数。</summary>
        public long Total { get; init; }

        /// <summary>本次返回条数。</summary>
        public int Count { get; init; }

        /// <summary>事件列表（最新在前）。</summary>
        public List<AcsEventRecordDto> Items { get; init; } = new();
    }

    /// <summary>
    /// 事件管道状态（<c>GET /api/events/status</c>）：库状态 + 队列状态。
    /// 队列状态在 B‑2（队列三后端）接入后填充。
    /// </summary>
    public sealed class AcsEventPipelineStatus
    {
        /// <summary>事件库状态。</summary>
        public AcsEventStoreStatistics Store { get; init; } = new();

        /// <summary>队列状态（未接入时为 null）。</summary>
        public AcsEventQueueStatus? Queue { get; init; }

        /// <summary>抓拍事件回调入口状态（收到多少、后台投递失败多少次、最近事件时间）。</summary>
        public SnapEventIngestStatus? SnapIngest { get; init; }
    }

    /// <summary>事件队列运行状态。</summary>
    public sealed class AcsEventQueueStatus
    {        /// <summary>队列后端（None / Msmq / RabbitMq）。</summary>
        public string Provider { get; init; } = string.Empty;

        /// <summary>队列是否可用。</summary>
        public bool Ready { get; init; }

        /// <summary>队列名。</summary>
        public string QueueName { get; init; } = string.Empty;

        /// <summary>最近一次错误。</summary>
        public string? LastError { get; init; }

        /// <summary>最近一次错误时间。</summary>
        public DateTimeOffset? LastErrorAt { get; init; }

        /// <summary>投递成功条数。</summary>
        public long Published { get; init; }

        /// <summary>投递失败条数。</summary>
        public long PublishFailed { get; init; }

        /// <summary>消费成功（入库）条数。</summary>
        public long Consumed { get; init; }

        /// <summary>消费失败条数。</summary>
        public long ConsumeFailed { get; init; }

        /// <summary>转发下游成功条数。</summary>
        public long Forwarded { get; init; }

        /// <summary>转发被跳过条数（不在判定规则内）。</summary>
        public long ForwardSkipped { get; init; }

        /// <summary>重复事件不再转发条数。</summary>
        public long ForwardDuplicates { get; init; }

        /// <summary>转发失败条数。</summary>
        public long ForwardFailed { get; init; }

        /// <summary>进死信的条数。</summary>
        public long DeadLettered { get; init; }

        /// <summary>Spool 落盘条数。</summary>
        public long Spooled { get; init; }

        /// <summary>Spool 重放条数。</summary>
        public long Replayed { get; init; }
    }

    /// <summary>抓拍事件回调入口的运行状态（<c>GET /api/events/status</c> 的 <c>snapIngest</c>）。</summary>
    public sealed class SnapEventIngestStatus
    {
        /// <summary>是否启用抓拍暂存（暂存表已删除，恒为 false；字段保留以兼容既有调用方）</summary>
        public bool StagingEnabled { get; init; }

        /// <summary>回调收到的门禁事件总数。</summary>
        public long TotalReceived { get; init; }

        /// <summary>其中判定为门禁事件的数量。</summary>
        public long AccessControlEvents { get; init; }

        /// <summary>后台投递失败次数（原"暂存失败"，语义已随暂存表移除而变为"落图/组装/入队失败"）</summary>
        public long StageFailed { get; init; }

        /// <summary>同步兜底处理次数（已不再回退同步处理，恒为 0；字段保留以兼容既有调用方）</summary>
        public long FallbackDispatched { get; init; }

        /// <summary>内存队列中等待后台投递的条数</summary>
        public int Buffered { get; init; }

        /// <summary>最近一次收到事件的时间。</summary>
        public DateTimeOffset? LastEventAt { get; init; }
    }
}
