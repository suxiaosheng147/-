using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.Queue;
using System.Text.Json;
using System.Threading.Channels;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件发布器：生产端（SDK 回调 / 对账 / 手工补录）调用 <see cref="Publish"/>，
    /// 只做非阻塞入队；真正的投递由 <see cref="AcsEventPublishWorker"/> 在托管线程完成。
    ///
    /// <para>
    /// 内存缓冲满、队列不可用或投递重试超限时，事件落 <see cref="AcsEventSpool"/>，
    /// 保证"回调线程不被阻塞"和"事件不丢"。
    /// </para>
    /// </summary>
    public sealed class AcsEventPublisher
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        private readonly Channel<AcsEventEnvelope> _channel;
        private readonly IEventQueue _queue;
        private readonly AcsEventSpool _spool;
        private readonly AcsEventPipelineStats _stats;
        private readonly AcsEventQueueOptions _options;
        private readonly ILogger<AcsEventPublisher> _logger;

        public AcsEventPublisher(
            IEventQueue queue,
            AcsEventSpool spool,
            AcsEventPipelineStats stats,
            AcsEventQueueOptions options,
            ILogger<AcsEventPublisher> logger)
        {
            _queue = queue;
            _spool = spool;
            _stats = stats;
            _options = options;
            _logger = logger;

            _channel = Channel.CreateBounded<AcsEventEnvelope>(new BoundedChannelOptions(Math.Max(options.PendingBufferSize, 1024))
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropWrite,
                AllowSynchronousContinuations = false,
            });
        }

        /// <summary>投递任务读取端（由 <see cref="AcsEventPublishWorker"/> 消费）。</summary>
        public ChannelReader<AcsEventEnvelope> Reader => _channel.Reader;

        /// <summary>
        /// 投递一条事件（非阻塞，可在 SDK 原生回调线程直接调用）。
        /// 返回 false 表示内存缓冲已满、已转落 Spool。
        /// </summary>
        public bool Publish(AcsEventEnvelope envelope)
        {
            if (!_options.Enabled)
            {
                return false;
            }

            if (_channel.Writer.TryWrite(envelope))
            {
                return true;
            }

            // 缓冲满：落盘（不阻塞回调线程）
            _stats.IncPublishFailed();
            _ = _spool.WriteAsync(envelope, CancellationToken.None);

            return false;
        }

        /// <summary>把一条事件真正投递到队列（失败重试，超限落 Spool）。</summary>
        public async Task<bool> PublishToQueueAsync(AcsEventEnvelope envelope, CancellationToken ct = default)
        {
            if (!_options.Enabled)
            {
                return false;
            }

            // 队列不可用：直接落盘，避免每条都等满重试
            if (!_queue.IsReady)
            {
                await _spool.WriteAsync(envelope, ct);
                _stats.IncPublishFailed();
                return false;
            }

            var body = JsonSerializer.Serialize(envelope, JsonOptions);
            var maxAttempts = Math.Max(_options.PublishMaxAttempts, 1);

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                if (await _queue.SendAsync(body, envelope.EventSerialNo, ct))
                {
                    _stats.IncPublished();
                    return true;
                }

                if (attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(_options.PublishRetryDelaySeconds, 1)), ct);
                }
            }

            _logger.LogWarning(
                "事件投递失败，已落 Spool：{DeviceId}/{EventSerialNo}",
                envelope.DeviceId,
                envelope.EventSerialNo);

            await _spool.WriteAsync(envelope, ct);
            _stats.IncPublishFailed();

            return false;
        }
    }

    /// <summary>
    /// 事件投递后台服务：把 <see cref="AcsEventPublisher"/> 缓冲区里的事件逐条投进队列。
    /// </summary>
    public sealed class AcsEventPublishWorker : BackgroundService
    {
        private readonly AcsEventPublisher _publisher;
        private readonly IEventQueue _queue;
        private readonly ILogger<AcsEventPublishWorker> _logger;

        public AcsEventPublishWorker(
            AcsEventPublisher publisher,
            IEventQueue queue,
            ILogger<AcsEventPublishWorker> logger)
        {
            _publisher = publisher;
            _queue = queue;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 与消费者同理：先让出启动流程，避免同步建连接阻塞 Kestrel 监听
            await Task.Yield();

            // 启动时尝试建连接 / 建队列；失败不阻塞宿主，事件会走 Spool
            await _queue.EnsureReadyAsync(stoppingToken);

            LogHelper.Info($"事件投递服务已启动，队列后端：{_queue.ProviderName} / {_queue.QueueName}");

            try
            {
                await foreach (var envelope in _publisher.Reader.ReadAllAsync(stoppingToken))
                {
                    try
                    {
                        await _publisher.PublishToQueueAsync(envelope, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "事件投递异常");
                        LogHelper.Error("事件投递异常：", ex);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
        }
    }
}
