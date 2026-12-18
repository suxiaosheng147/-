using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Services.Queue;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件管道计数器（进程内）：投递 / 消费 / 转发 / 死信。
    /// 由各环节递增，<c>GET /api/events/status</c> 读取展示。
    /// </summary>
    public sealed class AcsEventPipelineStats
    {
        private long _published;
        private long _publishFailed;
        private long _consumed;
        private long _consumeFailed;
        private long _forwarded;
        private long _forwardSkipped;
        private long _forwardDuplicates;
        private long _forwardFailed;
        private long _deadLettered;

        /// <summary>投递成功条数。</summary>
        public void IncPublished() => Interlocked.Increment(ref _published);

        /// <summary>投递失败（落 Spool）条数。</summary>
        public void IncPublishFailed() => Interlocked.Increment(ref _publishFailed);

        /// <summary>消费成功条数。</summary>
        public void IncConsumed(long count = 1) => Interlocked.Add(ref _consumed, count);

        /// <summary>消费失败条数。</summary>
        public void IncConsumeFailed() => Interlocked.Increment(ref _consumeFailed);

        /// <summary>转发成功条数。</summary>
        public void IncForwarded() => Interlocked.Increment(ref _forwarded);

        /// <summary>转发跳过条数（无转发报文）。</summary>
        public void IncForwardSkipped() => Interlocked.Increment(ref _forwardSkipped);

        /// <summary>重复事件不再转发条数。</summary>
        public void IncForwardDuplicates(long count = 1) => Interlocked.Add(ref _forwardDuplicates, count);

        /// <summary>转发失败条数。</summary>
        public void IncForwardFailed() => Interlocked.Increment(ref _forwardFailed);

        /// <summary>进死信条数。</summary>
        public void IncDeadLettered() => Interlocked.Increment(ref _deadLettered);

        /// <summary>生成对外的队列状态。</summary>
        public AcsEventQueueStatus ToQueueStatus(IEventQueue queue, string queueName, long spooled, long replayed)
            => new()
            {
                Provider = queue.ProviderName,
                Ready = queue.IsReady,
                QueueName = queueName,
                LastError = queue.LastError,
                LastErrorAt = queue.LastErrorAt,
                Published = Interlocked.Read(ref _published),
                PublishFailed = Interlocked.Read(ref _publishFailed),
                Consumed = Interlocked.Read(ref _consumed),
                ConsumeFailed = Interlocked.Read(ref _consumeFailed),
                Forwarded = Interlocked.Read(ref _forwarded),
                ForwardSkipped = Interlocked.Read(ref _forwardSkipped),
                ForwardDuplicates = Interlocked.Read(ref _forwardDuplicates),
                ForwardFailed = Interlocked.Read(ref _forwardFailed),
                DeadLettered = Interlocked.Read(ref _deadLettered),
                Spooled = spooled,
                Replayed = replayed,
            };
    }
}
