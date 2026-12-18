using DahuaMachineDocking.WebApi.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using System.Text;

namespace DahuaMachineDocking.WebApi.Services.Queue
{
    /// <summary>
    /// RabbitMQ 后端（<c>Provider=RabbitMq</c>），AMQP 0-9-1。
    ///
    /// <para>
    /// 使用 RabbitMQ.Client 6.x 的稳定同步 API（<c>IModel</c>）。
    /// Broker 不可达时 <see cref="EnsureReadyAsync"/> 返回 false，进程与其它接口不受影响，
    /// 事件由生产端落 Spool；<c>GET /api/events/status</c> 的 <c>queue.ready=false</c> 会给出原因。
    /// </para>
    /// </summary>
    public sealed class RabbitMqEventQueue : IEventQueue
    {
        private readonly AcsEventQueueOptions _options;
        private readonly ILogger<RabbitMqEventQueue> _logger;

        private readonly object _gate = new();
        private IConnection? _connection;
        private IModel? _channel;
        private string? _lastError;
        private DateTimeOffset? _lastErrorAt;

        public RabbitMqEventQueue(AcsEventQueueOptions options, ILogger<RabbitMqEventQueue> logger)
        {
            _options = options;
            _logger = logger;
        }

        /// <inheritdoc />
        public string ProviderName => "RabbitMq";

        /// <inheritdoc />
        public string QueueName => _options.QueueName;

        /// <inheritdoc />
        public bool IsReady
        {
            get
            {
                lock (_gate)
                {
                    return _channel is { IsOpen: true };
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

        /// <inheritdoc />
        public Task<bool> EnsureReadyAsync(CancellationToken ct = default)
        {
            lock (_gate)
            {
                if (_channel is { IsOpen: true })
                {
                    return Task.FromResult(true);
                }

                // 退避：连接失败后 ReconnectDelaySeconds 内不再重试，避免队列不可用时刷屏
                var retryDelay = TimeSpan.FromSeconds(Math.Max(_options.RabbitMq.ReconnectDelaySeconds, 1));
                if (_lastErrorAt is { } lastErrorAt && DateTimeOffset.UtcNow - lastErrorAt < retryDelay)
                {
                    return Task.FromResult(false);
                }

                try
                {
                    CloseUnlocked();

                    var rabbit = _options.RabbitMq;

                    var factory = new ConnectionFactory
                    {
                        HostName = rabbit.HostName,
                        Port = rabbit.Port,
                        VirtualHost = rabbit.VirtualHost,
                        UserName = rabbit.UserName,
                        Password = rabbit.Password,
                        AutomaticRecoveryEnabled = true,
                        NetworkRecoveryInterval = TimeSpan.FromSeconds(Math.Max(rabbit.ReconnectDelaySeconds, 1)),
                        RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
                        DispatchConsumersAsync = false,
                    };

                    if (rabbit.UseTls)
                    {
                        factory.Ssl = new SslOption { Enabled = true, ServerName = rabbit.HostName };
                    }

                    _connection = factory.CreateConnection("DahuaMachineDocking.WebApi");
                    _channel = _connection.CreateModel();

                    // durable 队列（消息持久化于 broker，重启不丢）
                    _channel.QueueDeclare(
                        queue: QueueName,
                        durable: rabbit.Durable,
                        exclusive: false,
                        autoDelete: false,
                        arguments: null);

                    if (rabbit.PrefetchCount > 0)
                    {
                        _channel.BasicQos(0, rabbit.PrefetchCount, global: false);
                    }

                    _lastError = null;
                    LogHelper.Info($"事件队列已就绪：RabbitMq / {rabbit.HostName}:{rabbit.Port} / {QueueName}");
                    return Task.FromResult(true);
                }
                catch (Exception ex)
                {
                    RecordError($"RabbitMQ 不可用（{_options.RabbitMq.HostName}:{_options.RabbitMq.Port}）：{ex.Message}");
                    _logger.LogWarning(ex, "RabbitMQ 连接失败，事件将落 Spool 等待重放");
                    CloseUnlocked();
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
                    if (_channel == null)
                    {
                        return Task.FromResult(false);
                    }

                    var properties = _channel.CreateBasicProperties();
                    properties.Persistent = _options.RabbitMq.Durable;
                    properties.MessageId = messageId ?? string.Empty;
                    properties.ContentType = "application/json";

                    _channel.BasicPublish(
                        exchange: string.Empty,
                        routingKey: QueueName,
                        basicProperties: properties,
                        body: Encoding.UTF8.GetBytes(body));
                }

                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                RecordError($"RabbitMQ 投递失败：{ex.Message}");
                _logger.LogError(ex, "RabbitMQ 投递失败");
                Close();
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
                lock (_gate)
                {
                    if (_channel == null)
                    {
                        return Task.FromResult<IReadOnlyList<EventQueueMessage>>(batch);
                    }

                    for (var i = 0; i < Math.Max(max, 1); i++)
                    {
                        var result = _channel.BasicGet(QueueName, autoAck: false);
                        if (result == null)
                        {
                            break;
                        }

                        batch.Add(new EventQueueMessage
                        {
                            Id = result.DeliveryTag.ToString(),
                            Body = Encoding.UTF8.GetString(result.Body.ToArray()),
                            Native = result.DeliveryTag,
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                RecordError($"RabbitMQ 接收失败：{ex.Message}");
                _logger.LogError(ex, "RabbitMQ 接收失败");
                Close();
            }

            return Task.FromResult<IReadOnlyList<EventQueueMessage>>(batch);
        }

        /// <inheritdoc />
        public Task CompleteAsync(EventQueueMessage message, CancellationToken ct = default)
        {
            if (message.Native is not ulong deliveryTag)
            {
                return Task.CompletedTask;
            }

            try
            {
                lock (_gate)
                {
                    _channel?.BasicAck(deliveryTag, multiple: false);
                }
            }
            catch (Exception ex)
            {
                RecordError($"RabbitMQ ack 失败：{ex.Message}");
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task AbandonAsync(EventQueueMessage message, CancellationToken ct = default)
        {
            if (message.Native is not ulong deliveryTag)
            {
                return Task.CompletedTask;
            }

            try
            {
                lock (_gate)
                {
                    // requeue=true：放回队列，由重试上限控制最终进死信
                    _channel?.BasicNack(deliveryTag, multiple: false, requeue: true);
                }
            }
            catch (Exception ex)
            {
                RecordError($"RabbitMQ requeue 失败：{ex.Message}");
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            Close();
            return ValueTask.CompletedTask;
        }

        private void Close()
        {
            lock (_gate)
            {
                CloseUnlocked();
            }
        }

        private void CloseUnlocked()
        {
            try
            {
                _channel?.Close();
                _channel?.Dispose();
            }
            catch
            {
                // 忽略关闭异常
            }
            finally
            {
                _channel = null;
            }

            try
            {
                _connection?.Close();
                _connection?.Dispose();
            }
            catch
            {
                // 忽略关闭异常
            }
            finally
            {
                _connection = null;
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
