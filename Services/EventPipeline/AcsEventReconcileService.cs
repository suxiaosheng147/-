using DaHuaMachineDocking.Distribute;
using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 历史事件对账：定时（或手动）从设备侧拉取门禁记录，补齐实时回调丢掉的事件。
    ///
    /// <para>
    /// 数据源是既有的 <c>QueryDoorRecord.Query</c>（SDK <c>FindRecord</c>/<c>FindNextRecord</c> 分页，
    /// 按天目录下载抓拍图），<b>设备侧参数与解析逻辑保持原样</b>；
    /// 拉回来的 <c>Events</c> 直接构造信封投进事件管道，与实时回调共用去重键。
    /// </para>
    /// <para>
    /// 增量窗口：<c>上次对账时间 − OverlapSeconds → 现在</c>；首次按 <c>LookbackSeconds</c> 回看。
    /// </para>
    /// </summary>
    public sealed class AcsEventReconcileService : BackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly Settings _settings;
        private readonly AcsEventPublisher _publisher;
        private readonly AcsEventReconcileOptions _options;
        private readonly ILogger<AcsEventReconcileService> _logger;

        private readonly ConcurrentDictionary<string, DateTimeOffset> _lastRunAt = new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _runLock = new(1, 1);

        public AcsEventReconcileService(
            DeviceManager devices,
            Settings settings,
            AcsEventPublisher publisher,
            AcsEventReconcileOptions options,
            ILogger<AcsEventReconcileService> logger)
        {
            _devices = devices;
            _settings = settings;
            _publisher = publisher;
            _options = options;
            _logger = logger;
        }

        /// <summary>是否启用定时对账。</summary>
        public bool IsEnabled => _options.Enabled;

        /// <summary>
        /// 执行一次对账。
        /// </summary>
        /// <param name="from">区间起点（null = 按增量窗口）。</param>
        /// <param name="to">区间终点（null = 现在）。</param>
        /// <param name="maxPages">单设备最多批次（每批 20 条）。</param>
        /// <param name="deviceIds">目标设备（null = 配置白名单 / 全部在线）。</param>
        /// <param name="ct">取消令牌。</param>
        public async Task<AcsReconcileResult> RunOnceAsync(
            DateTimeOffset? from,
            DateTimeOffset? to,
            int? maxPages,
            IReadOnlyList<string>? deviceIds,
            CancellationToken ct = default)
        {
            await _runLock.WaitAsync(ct);
            try
            {
                return await RunCoreAsync(from, to, maxPages, deviceIds, ct);
            }
            finally
            {
                _runLock.Release();
            }
        }

        private async Task<AcsReconcileResult> RunCoreAsync(
            DateTimeOffset? from,
            DateTimeOffset? to,
            int? maxPages,
            IReadOnlyList<string>? deviceIds,
            CancellationToken ct)
        {
            var stopwatch = Stopwatch.StartNew();

            var targets = ResolveTargets(deviceIds);
            var end = to ?? DateTimeOffset.Now;
            var maxEvents = Math.Max(maxPages ?? _options.MaxPagesPerRun, 1) * 20;

            var items = new List<AcsReconcileDeviceResult>(targets.Count);

            foreach (var machine in targets)
            {
                ct.ThrowIfCancellationRequested();

                var deviceId = machine.MachineSN;
                var start = ResolveStart(deviceId, from, end);

                try
                {
                    var events = await Task.Run(
                        () => QueryDoorRecord.Query(
                            machine.lLoginID,
                            start.LocalDateTime,
                            end.LocalDateTime,
                            _settings.PicturePath,
                            _settings.PictureUrl),
                        ct);

                    events ??= new List<Events>();

                    var truncated = events.Count > maxEvents;
                    var toPublish = truncated ? events.Take(maxEvents) : events;
                    var published = 0;

                    foreach (var eventsItem in toPublish)
                    {
                        if (_publisher.Publish(AcsEventEnvelope.FromEvents(eventsItem, AcsEventRecordFactory.SourceReconcile)))
                        {
                            published++;
                        }
                    }

                    _lastRunAt[deviceId] = end;

                    items.Add(new AcsReconcileDeviceResult
                    {
                        DeviceId = deviceId,
                        From = start,
                        To = end,
                        Count = events.Count,
                        Published = published,
                        Truncated = truncated,
                    });
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // 单设备对账失败：下一轮会重试，不影响其它设备
                    _logger.LogWarning(ex, "设备 {DeviceId} 对账失败", deviceId);

                    items.Add(new AcsReconcileDeviceResult
                    {
                        DeviceId = deviceId,
                        From = start,
                        To = end,
                        Error = ex.Message,
                    });
                }
            }

            stopwatch.Stop();

            var result = new AcsReconcileResult
            {
                Devices = targets.Count,
                Events = items.Sum(i => i.Count),
                Published = items.Sum(i => i.Published),
                ElapsedMs = stopwatch.ElapsedMilliseconds,
                Items = items,
            };

            if (result.Devices > 0)
            {
                LogHelper.Info($"事件对账完成：设备 {result.Devices} 台，事件 {result.Events} 条，投递 {result.Published} 条，耗时 {result.ElapsedMs}ms");
            }

            return result;
        }

        /// <summary>解析目标设备：显式参数 → 配置白名单 → 全部在线。</summary>
        private List<im_machine> ResolveTargets(IReadOnlyList<string>? deviceIds)
        {
            var online = _devices.Snapshot()
                .Where(machine => machine.lLoginID != IntPtr.Zero)
                .ToList();

            var filter = deviceIds is { Count: > 0 }
                ? deviceIds
                : _options.Devices.Count > 0
                    ? _options.Devices
                    : null;

            if (filter is { Count: > 0 })
            {
                var wanted = filter.ToHashSet(StringComparer.OrdinalIgnoreCase);
                online = online.Where(machine => wanted.Contains(machine.MachineSN)).ToList();
            }

            return online
                .Take(Math.Max(_options.MaxDevicesPerRun, 1))
                .ToList();
        }

        /// <summary>解析单台设备的查询起点。</summary>
        private DateTimeOffset ResolveStart(string deviceId, DateTimeOffset? from, DateTimeOffset end)
        {
            if (from.HasValue)
            {
                return from.Value;
            }

            if (_lastRunAt.TryGetValue(deviceId, out var last))
            {
                return last.AddSeconds(-Math.Max(_options.OverlapSeconds, 0));
            }

            return end.AddSeconds(-Math.Max(_options.LookbackSeconds, 60));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 与消费者同理：对账里有同步 SDK 调用，先让出宿主启动流程
            await Task.Yield();

            if (!_options.Enabled)
            {
                LogHelper.Info("事件对账已禁用（Dahua:EventReconcile:Enabled=false）");
                return;
            }

            // 启动补账：覆盖进程停机期间漏掉的事件
            if (_options.StartupBackfill && _options.StartupBackfillHours > 0)
            {
                try
                {
                    var end = DateTimeOffset.Now;
                    var backfill = await RunOnceAsync(
                        end.AddHours(-Math.Max(_options.StartupBackfillHours, 1)),
                        end,
                        null,
                        null,
                        stoppingToken);

                    if (backfill.Events > 0)
                    {
                        LogHelper.Info($"启动补账：设备 {backfill.Devices} 台，事件 {backfill.Events} 条，投递 {backfill.Published} 条");
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "启动补账失败，后续由定时对账继续补偿");
                }
            }

            var interval = TimeSpan.FromSeconds(Math.Max(_options.IntervalSeconds, 10));
            LogHelper.Info($"事件定时对账已启动，间隔 {interval.TotalSeconds:0} 秒，单轮上限 {_options.MaxEventsPerRun} 条/设备");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                try
                {
                    await RunOnceAsync(null, null, null, null, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "定时对账异常");
                    LogHelper.Error("定时对账异常：", ex);
                }
            }
        }
    }
}
