using System.Threading.Channels;

namespace DahuaMachineDocking.WebApi.Services.Queue
{
    /// <summary>队列里的一条消息。</summary>
    public sealed class EventQueueMessage
    {
        /// <summary>消息标识（MSMQ 的 Id / RabbitMQ 的 delivery tag / 进程内的序号）。</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>消息体（事件信封 JSON）。</summary>
        public string Body { get; init; } = string.Empty;

        /// <summary>投递次数（部分后端不提供，按 1 计）。</summary>
        public int DeliveryCount { get; init; } = 1;

        /// <summary>后端原生消息对象（MSMQ Message / RabbitMQ deliveryTag），用于 ack / requeue。</summary>
        public object? Native { get; init; }
    }

    /// <summary>
    /// 事件队列后端统一接口。
    ///
    /// <para>
    /// 生产端只投递原始事件信封，不做业务判定；消费端拿到消息后落库与转发。
    /// 后端不可用时 <see cref="IsReady"/> 为 false、<see cref="LastError"/> 给出原因，
    /// 生产端会把事件落 Spool 文件（见 <c>AcsEventSpool</c>），不会丢事件。
    /// </para>
    /// </summary>
    public interface IEventQueue : IAsyncDisposable
    {
        /// <summary>后端名（None / Msmq / RabbitMq）。</summary>
        string ProviderName { get; }

        /// <summary>队列名。</summary>
        string QueueName { get; }

        /// <summary>后端当前是否可用。</summary>
        bool IsReady { get; }

        /// <summary>最近一次错误。</summary>
        string? LastError { get; }

        /// <summary>最近一次错误时间。</summary>
        DateTimeOffset? LastErrorAt { get; }

        /// <summary>确保队列可用（建连接 / 建队列）；失败返回 false 并记录原因。</summary>
        Task<bool> EnsureReadyAsync(CancellationToken ct = default);

        /// <summary>投递一条消息。</summary>
        Task<bool> SendAsync(string body, string? messageId = null, CancellationToken ct = default);

        /// <summary>取一批消息（无消息时最多等待 <paramref name="wait"/>）。</summary>
        Task<IReadOnlyList<EventQueueMessage>> ReceiveBatchAsync(
            int max,
            TimeSpan wait,
            CancellationToken ct = default);

        /// <summary>确认消息已处理（不可恢复的后端为空实现）。</summary>
        Task CompleteAsync(EventQueueMessage message, CancellationToken ct = default);

        /// <summary>放弃消息（重新入队 / 放回队列头）。</summary>
        Task AbandonAsync(EventQueueMessage message, CancellationToken ct = default);
    }

    /// <summary>
    /// 进程内队列（<c>Provider=None</c>）：单机默认，零外部依赖。
    ///
    /// 注意：进程内队列<b>不持久化</b>，重启时未消费的消息会丢；
    /// 生产端在进程内队列满/不可用时会落 Spool，重启后可重放。
    /// </summary>
    public sealed class InProcessEventQueue : IEventQueue
    {
        private readonly Channel<EventQueueMessage> _channel;
        private long _sequence;

        public InProcessEventQueue(string queueName, int capacity)
        {
            QueueName = queueName;

            _channel = Channel.CreateBounded<EventQueueMessage>(new BoundedChannelOptions(Math.Max(capacity, 1024))
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait,
                AllowSynchronousContinuations = false,
            });
        }

        /// <inheritdoc />
        public string ProviderName => "None";

        /// <inheritdoc />
        public string QueueName { get; }

        /// <inheritdoc />
        public bool IsReady => true;

        /// <inheritdoc />
        public string? LastError => null;

        /// <inheritdoc />
        public DateTimeOffset? LastErrorAt => null;

        /// <inheritdoc />
        public Task<bool> EnsureReadyAsync(CancellationToken ct = default) => Task.FromResult(true);

        /// <inheritdoc />
        public Task<bool> SendAsync(string body, string? messageId = null, CancellationToken ct = default)
            => Task.FromResult(_channel.Writer.TryWrite(new EventQueueMessage
            {
                Id = messageId ?? Interlocked.Increment(ref _sequence).ToString(),
                Body = body,
            }));

        /// <inheritdoc />
        public async Task<IReadOnlyList<EventQueueMessage>> ReceiveBatchAsync(
            int max,
            TimeSpan wait,
            CancellationToken ct = default)
        {
            var batch = new List<EventQueueMessage>(Math.Max(max, 1));

            // 先等第一条（最多 wait），之后把当前已就绪的尽量取完，降低空转
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(wait);

            try
            {
                var first = await _channel.Reader.ReadAsync(timeout.Token);
                batch.Add(first);
            }
            catch (OperationCanceledException)
            {
                return batch;
            }

            while (batch.Count < max && _channel.Reader.TryRead(out var next))
            {
                batch.Add(next);
            }

            return batch;
        }

        /// <inheritdoc />
        public Task CompleteAsync(EventQueueMessage message, CancellationToken ct = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task AbandonAsync(EventQueueMessage message, CancellationToken ct = default)
        {
            // 进程内队列没有 ack 语义：重投就是再写回队列
            _channel.Writer.TryWrite(message);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            _channel.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }
}
