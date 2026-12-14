using DahuaMachineDocking.WebApi.Options;
using Experimental.System.Messaging;

namespace DahuaMachineDocking.WebApi.Services.Queue
{
    /// <summary>
    /// Windows 消息队列后端（<c>Provider=Msmq</c>），走 <c>mqrt.dll</c>。
    ///
    /// <para>
    /// 队列路径默认 <c>.\Private$\{QueueName}</c>，可用 <c>Dahua:EventQueue:Msmq:QueuePath</c> 改。
    /// 非事务队列没有 ack 语义：取走即出队，<see cref="AbandonAsync"/> 的实现是"把消息重新发回队列"。
    /// </para>
    /// <para>
    /// MSMQ 功能未安装时 <see cref="EnsureReadyAsync"/> 返回 false，进程照常运行，
    /// 事件由生产端落 Spool，安装后重放即可。
    /// </para>
    /// </summary>
    public sealed class MsmqEventQueue : IEventQueue
    {
        private readonly AcsEventQueueOptions _options;
        private readonly ILogger<MsmqEventQueue> _logger;

        private readonly object _gate = new();
        private MessageQueue? _queue;
        private string? _lastError;
        private DateTimeOffset? _lastErrorAt;

        public MsmqEventQueue(AcsEventQueueOptions options, ILogger<MsmqEventQueue> logger)
        {
            _options = options;
            _logger = logger;
        }

        /// <inheritdoc />
        public string ProviderName => "Msmq";

        /// <inheritdoc />
        public string QueueName => _options.QueueName;

        /// <inheritdoc />
        public bool IsReady
        {
            get
            {
                lock (_gate)
                {
                    return _queue != null;
                }
            }
        }

        /// <inheritdoc />
        public string? LastError
        {
            get
            {
                lock (_gate)
                {
                    return _lastError;
                }
            }
        }

        /// <inheritdoc />
        public DateTimeOffset? LastErrorAt
        {
            get
            {
                lock (_gate)
                {
                    return _lastErrorAt;
                }
            }
        }

        /// <summary>解析队列路径（相对路径补成 <c>.\Private$\</c> 私有队列）。</summary>
        private string ResolvePath()
        {
            var configured = _options.Msmq.QueuePath;

            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured.Trim();
            }

            return $".\\Private$\\{_options.QueueName}";
        }

        /// <inheritdoc />
        public Task<bool> EnsureReadyAsync(CancellationToken ct = default)
        {
            lock (_gate)
            {
                if (_queue != null)
                {
                    return Task.FromResult(true);
                }

                var path = ResolvePath();

                try
                {
                    if (MessageQueue.Exists(path))
                    {
                        _queue = new MessageQueue(path);
                    }
                    else if (_options.Msmq.CreateIfMissing)
                    {
                        _queue = MessageQueue.Create(path, _options.Msmq.Transactional);
                        _logger.LogInformation("已创建 MSMQ 队列：{Path}", path);
                    }
                    else
                    {
                        RecordError($"MSMQ 队列不存在且未启用自动创建：{path}");
                        return Task.FromResult(false);
                    }

                    _queue.Formatter = new XmlMessageFormatter(new[] { typeof(string) });
                    _queue.MessageReadPropertyFilter.Body = true;
                    _queue.MessageReadPropertyFilter.Label = true;
                    _queue.MessageReadPropertyFilter.Id = true;

                    _lastError = null;
                    LogHelper.Info($"事件队列已就绪：Msmq / {path}");
                    return Task.FromResult(true);
                }
                catch (Exception ex)
                {
                    RecordError($"MSMQ 不可用（{path}）：{ex.Message}");
                    _logger.LogError(ex, "MSMQ 队列初始化失败：{Path}", path);
                    return Task.FromResult(false);
                }
            }
        }

        /// <inheritdoc />
        public Task<bool> SendAsync(string body, string? messageId = null, CancellationToken ct = default)
        {
            if (!IsReady && !EnsureReadyAsync(ct).GetAwaiter().GetResult())
            {
                return Task.FromResult(false);
            }

            try
            {
                lock (_gate)
                {
                    if (_queue == null)
                    {
                        return Task.FromResult(false);
                    }

                    using var message = new Message(body)
                    {
                        Formatter = new XmlMessageFormatter(new[] { typeof(string) }),
                        Label = _options.Msmq.LabelPrefix + (messageId ?? string.Empty),
                        Recoverable = true,
                    };

                    _queue.Send(message, _options.Msmq.Transactional
                        ? MessageQueueTransactionType.Single
                        : MessageQueueTransactionType.None);
                }

                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                RecordError($"MSMQ 投递失败：{ex.Message}");
                _logger.LogError(ex, "MSMQ 投递失败");
                ResetQueue();
                return Task.FromResult(false);
            }
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<EventQueueMessage>> ReceiveBatchAsync(
            int max,
            TimeSpan wait,
            CancellationToken ct = default)
        {
            var batch = new List<EventQueueMessage>(Math.Max(max, 1));

            if (!IsReady && !EnsureReadyAsync(ct).GetAwaiter().GetResult())
            {
                return Task.FromResult<IReadOnlyList<EventQueueMessage>>(batch);
            }

            try
            {
                for (var i = 0; i < Math.Max(max, 1); i++)
                {
                    Message? message;

                    lock (_gate)
                    {
                        if (_queue == null)
                        {
                            break;
                        }

                        // 第一条最多等 wait，之后不等待（尽量批量取完）
                        var timeout = i == 0 ? wait : TimeSpan.Zero;

                        try
                        {
                            message = _queue.Receive(timeout, _options.Msmq.Transactional
                                ? MessageQueueTransactionType.Single
                                : MessageQueueTransactionType.None);
                        }
                        catch (MessageQueueException ex) when (ex.MessageQueueErrorCode == MessageQueueErrorCode.IOTimeout)
                        {
                            break;
                        }
                    }

                    if (message == null)
                    {
                        break;
                    }

                    var body = message.Body as string ?? string.Empty;

                    batch.Add(new EventQueueMessage
                    {
                        Id = message.Id ?? string.Empty,
                        Body = body,
                        Native = message,
                    });

                    message.Dispose();
                }
            }
            catch (Exception ex)
            {
                RecordError($"MSMQ 接收失败：{ex.Message}");
                _logger.LogError(ex, "MSMQ 接收失败");
                ResetQueue();
            }

            return Task.FromResult<IReadOnlyList<EventQueueMessage>>(batch);
        }

        /// <inheritdoc />
        public Task CompleteAsync(EventQueueMessage message, CancellationToken ct = default)
            => Task.CompletedTask;

        /// <inheritdoc />
        public Task AbandonAsync(EventQueueMessage message, CancellationToken ct = default)
        {
            // 非事务队列无法 requeue：重新发一条回去（消息体一致，消费端按去重键幂等）
            return SendAsync(message.Body, message.Id, ct);
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            ResetQueue();
            return ValueTask.CompletedTask;
        }

        private void ResetQueue()
        {
            lock (_gate)
            {
                try
                {
                    _queue?.Dispose();
                }
                catch
                {
                    // 忽略释放异常
                }

                _queue = null;
            }
        }

        private void RecordError(string message)
        {
            lock (_gate)
            {
                _lastError = message;
                _lastErrorAt = DateTimeOffset.UtcNow;
            }
        }
    }
}
