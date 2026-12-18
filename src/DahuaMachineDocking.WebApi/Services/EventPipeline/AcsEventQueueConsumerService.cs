using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.Queue;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件消费者：从队列批量取消息 → 落库（去重幂等）→ 对"本次真正新增"的事件转发下游。
    ///
    /// <para>
    /// 失败处理：入库失败按 <c>Consumer:MaxAttempts</c> 重投（<see cref="IEventQueue.AbandonAsync"/>），
    /// 超过上限写死信文件并确认消息；转发失败只记日志，不影响入库（历史可查、可重放）。
    /// </para>
    /// </summary>
    public sealed class AcsEventQueueConsumerService : BackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IEventQueue _queue;
        private readonly AcsEventStore _store;
        private readonly AcsEventPublisher _publisher;
        private readonly AcsEventSpool _spool;
        private readonly AcsAlarmForwardService _forward;
        private readonly AcsEventPipelineStats _stats;
        private readonly AcsEventQueueOptions _options;
        private readonly ILogger<AcsEventQueueConsumerService> _logger;

        // 去重键 → 入库失败次数（内存态，重启清零；事件体本身仍是幂等的）
        private readonly ConcurrentDictionary<string, int> _attempts = new(StringComparer.Ordinal);

        public AcsEventQueueConsumerService(
            IEventQueue queue,
            AcsEventStore store,
            AcsEventPublisher publisher,
            AcsEventSpool spool,
            AcsAlarmForwardService forward,
            AcsEventPipelineStats stats,
            AcsEventQueueOptions options,
            ILogger<AcsEventQueueConsumerService> logger)
        {
            _queue = queue;
            _store = store;
            _publisher = publisher;
            _spool = spool;
            _forward = forward;
            _stats = stats;
            _options = options;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 关键：MSMQ / RabbitMQ 的部分调用是同步实现，若在 StartAsync 期间同步阻塞，
            // 会拖住宿主启动（Kestrel 不监听）。先让出一次，保证后台服务与宿主启动解耦。
            await Task.Yield();

            if (!_options.Consumer.Enabled)
            {
                LogHelper.Info("事件消费者已禁用（Dahua:EventQueue:Consumer:Enabled=false），事件只投递不落库");
                return;
            }

            var ready = await _queue.EnsureReadyAsync(stoppingToken);
            if (!ready)
            {
                LogHelper.Error($"事件队列不可用（{_queue.ProviderName}）：{_queue.LastError}（事件将落 Spool 等待重放）");
            }

            // 启动重放：上次进程退出时队列里没投出去的事件
            if (_options.ReplaySpoolOnStartup)
            {
                try
                {
                    await _spool.ReplayAsync(
                        (envelope, ct) => _publisher.PublishToQueueAsync(envelope, ct),
                        _options.ReplaySpoolDays,
                        stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Spool 重放失败，稍后由投递服务继续补偿");
                }
            }

            LogHelper.Info($"事件消费者已启动：{_queue.ProviderName} / {_queue.QueueName}");

            var batchSize = Math.Max(_options.Consumer.BatchSize, 1);
            var wait = TimeSpan.FromMilliseconds(Math.Max(_options.Consumer.FlushIntervalMs, 200));

            while (!stoppingToken.IsCancellationRequested)
            {
                IReadOnlyList<EventQueueMessage> messages;

                try
                {
                    messages = await _queue.ReceiveBatchAsync(batchSize, wait, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "事件消费拉取失败");
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(_options.Consumer.RetryDelaySeconds, 1)), stoppingToken);
                    continue;
                }

                if (messages.Count == 0)
                {
                    continue;
                }

                try
                {
                    await ProcessBatchAsync(messages, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // 单批处理异常不能杀掉消费者（否则事件只进队列不入库）
                    _logger.LogError(ex, "事件批处理异常，{Count} 条消息将在下一轮重投", messages.Count);
                    LogHelper.Error("事件批处理异常：", ex);
                    _stats.IncConsumeFailed();

                    foreach (var message in messages)
                    {
                        try
                        {
                            await _queue.AbandonAsync(message, stoppingToken);
                        }
                        catch
                        {
                            // 重投失败留给下一轮
                        }
                    }
                }
            }
        }

        private async Task ProcessBatchAsync(IReadOnlyList<EventQueueMessage> messages, CancellationToken ct)
        {
            // 批次链路标识：同一批消息的日志可串起来
            // ScopeContext 基于 AsyncLocal，作用域在 Dispose（方法退出）时结束
            var traceId = messages.Count == 1 ? $"event:{messages[0].Id}" : $"event-batch:{messages.Count}";
            using IDisposable scope = NLog.ScopeContext.PushProperty("traceId", traceId);

            await ProcessBatchCoreAsync(messages, ct);
        }

        private async Task ProcessBatchCoreAsync(IReadOnlyList<EventQueueMessage> messages, CancellationToken ct)
        {
            var envelopes = new List<(EventQueueMessage Message, AcsEventEnvelope Envelope)>(messages.Count);

            foreach (var message in messages)
            {
                AcsEventEnvelope? envelope;

                try
                {
                    envelope = JsonSerializer.Deserialize<AcsEventEnvelope>(message.Body, JsonOptions);
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "队列消息解析失败，已确认丢弃：{MessageId}", message.Id);
                    await WriteDeadLetterAsync(message, "报文解析失败");
                    await _queue.CompleteAsync(message, ct);
                    continue;
                }

                if (envelope == null)
                {
                    await _queue.CompleteAsync(message, ct);
                    continue;
                }

                envelope.QueueProvider = _queue.ProviderName;
                envelope.QueueMessageId = message.Id;

                envelopes.Add((message, envelope));
            }

            if (envelopes.Count == 0)
            {
                return;
            }

            var records = envelopes.Select(x => x.Envelope.ToRecord()).ToList();
            var result = await _store.AddBatchAsync(records, ct);

            if (!result.Success)
            {
                await HandleStoreFailureAsync(envelopes, result.Error, ct);
                return;
            }

            var insertedKeys = result.InsertedKeys ?? new HashSet<string>();
            var duplicates = 0;

            // 入库已成功：先计数，再逐条确认 + 转发（后处理失败不影响"已入库"的事实）
            _stats.IncConsumed(envelopes.Count);

            foreach (var (message, envelope) in envelopes)
            {
                _attempts.TryRemove(envelope.DedupKey, out _);

                try
                {
                    if (insertedKeys.Contains(envelope.DedupKey))
                    {
                        // 只有真正新增的事件才转发，避免"回调 + 对账"重复发下游
                        var outcome = await _forward.ForwardAsync(envelope, ct);

                        if (outcome == ForwardOutcome.Failed)
                        {
                            _logger.LogWarning(
                                "事件已入库但转发失败（可在下游按 eventId 幂等补发）：{EventSerialNo}",
                                envelope.EventSerialNo);
                        }
                        else if (outcome == ForwardOutcome.Skipped)
                        {
                            // 按规则跳过（认证失败 / 不在白名单 / 无图等）不是故障，不告警
                            _logger.LogDebug(
                                "事件已入库，按转发规则跳过：{EventSerialNo}",
                                envelope.EventSerialNo);
                        }
                    }
                    else
                    {
                        duplicates++;
                    }
                }
                catch (Exception ex)
                {
                    _stats.IncForwardFailed();
                    _logger.LogError(ex, "事件后处理异常：{EventSerialNo}", envelope.EventSerialNo);
                }
                finally
                {
                    await _queue.CompleteAsync(message, ct);
                }
            }

            if (duplicates > 0)
            {
                _stats.IncForwardDuplicates(duplicates);
                _logger.LogDebug("本批 {Count} 条事件为重复（未转发）", duplicates);
            }
        }

        private async Task HandleStoreFailureAsync(
            IReadOnlyList<(EventQueueMessage Message, AcsEventEnvelope Envelope)> envelopes,
            string? error,
            CancellationToken ct)
        {
            _stats.IncConsumeFailed();

            var maxAttempts = Math.Max(_options.Consumer.MaxAttempts, 1);

            foreach (var (message, envelope) in envelopes)
            {
                var attempts = _attempts.AddOrUpdate(envelope.DedupKey, 1, (_, current) => current + 1);

                if (attempts >= maxAttempts)
                {
                    _logger.LogError(
                        "事件入库连续失败 {Attempts} 次，转入死信：{EventSerialNo}（{Error}）",
                        attempts,
                        envelope.EventSerialNo,
                        error);

                    await WriteDeadLetterAsync(message, $"入库失败：{error}");
                    await _queue.CompleteAsync(message, ct);
                    _attempts.TryRemove(envelope.DedupKey, out _);
                    _stats.IncDeadLettered();
                    continue;
                }

                await _queue.AbandonAsync(message, ct);
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(_options.Consumer.RetryDelaySeconds, 1)), ct);
        }

        private async Task WriteDeadLetterAsync(EventQueueMessage message, string reason)
        {
            try
            {
                var path = Path.GetFullPath(_options.DeadLetterFile, AppContext.BaseDirectory);
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var line = JsonSerializer.Serialize(new
                {
                    at = DateTimeOffset.Now,
                    reason,
                    messageId = message.Id,
                    body = message.Body,
                }, JsonOptions);

                await File.AppendAllTextAsync(path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "写死信文件失败");
            }
        }
    }
}
