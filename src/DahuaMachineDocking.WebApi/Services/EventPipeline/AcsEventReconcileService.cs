using DahuaMachineDocking.WebApi.DeviceOps;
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
    /// <b>数据源有两路</b>，都来自大华设备：
    /// <list type="number">
    /// <item><b>门禁刷卡记录</b> — 经 <see cref="IDeviceOperations"/> 门面调 SDK <c>FindRecord</c>/<c>FindNextRecord</c> 分页，
    /// 按天目录下载抓拍图），<b>设备侧参数与解析逻辑保持原样</b>；
    /// 拉回来的 <c>Events</c> 直接构造信封投进事件管道，与实时回调共用去重键。</item>
    /// <item><b>报警记录</b> — 经 <see cref="IDeviceOperations"/> 门面调 SDK <c>FindRecord(ACCESS_ALARMRECORD)</c>，
    /// 只入库供查询、<b>不转发下游</b>（信封不填 <c>ForwardPayload</c>）：下游报文协议只有人脸/刷卡两种码值，
    /// 报警是另一类语义，硬塞进去会污染下游。</item>
    /// </list>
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
        private readonly IDeviceOperations _operations;
        private readonly ILogger<AcsEventReconcileService> _logger;

        private readonly ConcurrentDictionary<string, DateTimeOffset> _lastRunAt = new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _runLock = new(1, 1);

        public AcsEventReconcileService(
            DeviceManager devices,
            Settings settings,
            AcsEventPublisher publisher,
            AcsEventReconcileOptions options,
            IDeviceOperations operations,
            ILogger<AcsEventReconcileService> logger)
        {
            _devices = devices;
            _settings = settings;
            _publisher = publisher;
            _options = options;
            _operations = operations;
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
                    var doorResult = await _operations.QueryDoorRecordsRawAsync(
                        machine, start.LocalDateTime, end.LocalDateTime, ct);

                    var doorRecords = doorResult.Success
                        ? (doorResult.Data ?? new List<DoorRecordItem>())
                        : new List<DoorRecordItem>();

                    var truncated = doorRecords.Count > maxEvents;
                    var toPublish = truncated ? doorRecords.Take(maxEvents) : doorRecords;
                    var published = 0;

                    foreach (var record in toPublish)
                    {
                        // 取数层只返回设备原始记录（不再组装 Events）；
                        // 消费端直接从原始结构体构造信封，是否转发由转发服务按开门方式判定
                        var envelope = AcsEventEnvelope.FromCardRecord(
                            record.Raw,
                            AcsEventRecordFactory.SourceReconcile);

                        if (_publisher.Publish(envelope))
                        {
                            published++;
                        }
                    }

                    // 第二种数据源：设备上的报警记录（恶意开门、门未关等）。
                    // 单独拉、单独构造信封——不能走 FromEvents：那条映射把 Major 固定成 5、
                    // Minor 按门禁开门方式（emOpenMethod）归类，报警记录经由它会变成一条门禁认证事件，语义全错。
                    var alarmResult = await _operations.QueryAlarmRecordsAsync(
                        machine, start.LocalDateTime, end.LocalDateTime, ct);

                    var alarms = alarmResult.Success
                        ? (alarmResult.Data ?? new List<AlarmRecordInfo>())
                        : new List<AlarmRecordInfo>();

                    // 与刷卡记录同一上限：设备上的报警历史可能很长，
                    // 不截断会在某一轮一次性灌爆事件队列
                    var alarmsTruncated = alarms.Count > maxEvents;
                    var alarmsToPublish = alarmsTruncated ? alarms.Take(maxEvents) : alarms;
                    var alarmsPublished = 0;

                    foreach (var alarm in alarmsToPublish)
                    {
                        if (_publisher.Publish(ToAlarmEnvelope(alarm, deviceId)))
                        {
                            alarmsPublished++;
                        }
                    }

                    _lastRunAt[deviceId] = end;

                    items.Add(new AcsReconcileDeviceResult
                    {
                        DeviceId = deviceId,
                        From = start,
                        To = end,
                        Count = doorRecords.Count,
                        Published = published,
                        Truncated = truncated || alarmsTruncated,
                        Alarms = alarms.Count,
                        AlarmsPublished = alarmsPublished,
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
                Alarms = items.Sum(i => i.Alarms),
                AlarmsPublished = items.Sum(i => i.AlarmsPublished),
                ElapsedMs = stopwatch.ElapsedMilliseconds,
                Items = items,
            };

            if (result.Devices > 0)
            {
                LogHelper.Info(
                    $"事件对账完成：设备 {result.Devices} 台，" +
                    $"门禁事件 {result.Events} 条（投递 {result.Published} 条），" +
                    $"报警记录 {result.Alarms} 条（投递 {result.AlarmsPublished} 条），" +
                    $"耗时 {result.ElapsedMs}ms");
            }

            return result;
        }

        /// <summary>
        /// 报警记录 → 事件信封。
        ///
        /// <para>
        /// 与门禁刷卡记录（<see cref="AcsEventEnvelope.FromEvents"/>）的区别都是刻意的：
        /// <list type="number">
        /// <item><c>Major = 1</c>（报警），而不是固定成 5（门禁事件）；</item>
        /// <item><c>Minor</c> 用设备侧报警类型码，不做门禁开门方式（emOpenMethod）的归类；</item>
        /// <item><c>IsAccessControl = false</c>：它不是一次认证，没有成败、也没有开门方式；</item>
        /// <item><c>ForwardPayload</c> 保持 <c>null</c> —— 转发链路按"空载荷 = 只入库、不外发"处理，
        /// 于是报警记录只落在事件库（<c>dahua-events.db</c>）里供查询，不会给下游新增报文类型。</item>
        /// </list>
        /// </para>
        /// </summary>
        private static AcsEventEnvelope ToAlarmEnvelope(AlarmRecordInfo alarm, string deviceId)
        {
            // 原始报文 = 设备查询返回的报警记录（与门禁记录同口径，只入库不外发）
            var payload = AcsEventRecordFactory.SerializeRaw(alarm);

            return new AcsEventEnvelope
            {
                DeviceId = deviceId,
                Source = AcsEventRecordFactory.SourceReconcile,
                // 设备侧记录编号（nRecNo）在设备内唯一且稳定：
                // 同一区间重复对账得到同一个 eventSerialNo，去重键天然幂等
                EventSerialNo = $"{deviceId}_ALARM_{alarm.RecNo}",
                EventType = alarm.AlarmType,
                Major = 1,
                Minor = alarm.AlarmTypeCode,
                IsAccessControl = false,
                OpenMethod = null,
                Result = null,
                UserType = null,
                EmployeeNo = ParseAlarmEmployeeNo(alarm.UserId),
                EventTime = alarm.Time.HasValue
                    ? new DateTimeOffset(alarm.Time.Value)
                    : DateTimeOffset.Now,
                ReceivedAt = DateTimeOffset.Now,
                EnqueuedAt = DateTimeOffset.Now,
                Payload = payload,
                PayloadFormat = "json",
                PayloadBytes = System.Text.Encoding.UTF8.GetByteCount(payload),
                ForwardPayload = null,
            };
        }

        /// <summary>
        /// 从设备侧 UserID（<c>{10|20|30}{personId}-{设备SN}</c>）取出人员编号。
        /// 不符合格式返回 <c>null</c>——报警记录不因脏 UserID 被丢弃，只是少一个关联字段。
        /// </summary>
        private static string? ParseAlarmEmployeeNo(string? userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return null;

            int index = userId.IndexOf('-');
            string prefixPart = index > 0 ? userId[..index] : userId;

            // 前两位是人员类型（10 学生 / 20 家长 / 30 职工），其后才是人员 Id
            return prefixPart.Length > 2 ? prefixPart[2..] : null;
        }

        /// <summary>解析目标设备：显式参数 → 配置白名单 → 全部在线。</summary>
        private List<DeviceConnection> ResolveTargets(IReadOnlyList<string>? deviceIds)
        {
            var online = _devices.Snapshot()
                .Where(machine => _devices.IsOnline(machine.MachineSN))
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
