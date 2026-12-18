using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Models.EventStore;
using System.Threading.Channels;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>回调投递的一条原始事件（只在内存里传递，由后台线程落图并投递事件管道）</summary>
    /// <param name="DeviceSn">设备标识</param>
    /// <param name="Info">设备上报的门禁事件业务快照（回调入口已完成 SDK 结构体投影）</param>
    /// <param name="Picture">抓拍图字节（无图为 null）</param>
    /// <param name="EventTime">事件本地时间（回调入口解析，含 UTC→RealUTC→Now 回退）</param>
    public sealed record SnapIngestItem(string DeviceSn, SnapEventRawInfo Info, byte[]? Picture, DateTime EventTime);

    /// <summary>
    /// 抓拍事件的统一入口（回调只投递，落图 / 组装 / 入队全在后台线程）
    ///
    /// <para>
    /// 与参考实现（ISUP <c>IsupAmsService.OnAlarmReceived → Ingest</c>）同构：
    /// SDK 回调线程只做计数 + 入内存队列，<b>不做</b>文件或数据库 IO；
    /// 后台 <see cref="SnapEventDispatchWorker"/> 取出后交给 <see cref="SnapEventDispatcher"/>
    /// 完成"抓拍图落最终目录 → 组装 Events → 投递事件管道（队列 → 消费者 → 入库 + 转发下游）"。
    /// </para>
    /// <para>
    /// 不再落暂存表：不丢事件由 <see cref="AcsEventPublisher"/>（内存缓冲 + <see cref="AcsEventSpool"/> 落盘兜底）
    /// 与队列重投负责，漏掉的事件由历史对账（<see cref="AcsEventReconcileService"/>）补齐，
    /// 重复入库由事件库去重哈希拦掉。
    /// </para>
    /// </summary>
    public sealed class SnapEventIngestService
    {
        private readonly Channel<SnapIngestItem> _channel = Channel.CreateUnbounded<SnapIngestItem>(
            new UnboundedChannelOptions
            {
                SingleReader = true,
                AllowSynchronousContinuations = false,
            });

        private readonly SnapEventDispatcher _dispatcher;
        private readonly ILogger<SnapEventIngestService> _logger;

        private long _totalReceived;
        private long _accessControlEvents;
        private long _dispatchFailed;
        private long _buffered;
        private DateTimeOffset? _lastEventAt;

        public SnapEventIngestService(
            SnapEventDispatcher dispatcher,
            ILogger<SnapEventIngestService> logger)
        {
            _dispatcher = dispatcher;
            _logger = logger;
        }

        /// <summary>内存队列读取端（后台投递服务消费）</summary>
        public ChannelReader<SnapIngestItem> Reader => _channel.Reader;

        /// <summary>回调入口计数与状态</summary>
        public SnapEventIngestStatus GetStatus() => new()
        {
            // 暂存表已删除：SDK 回调始终走"内存队列 → 后台投递"，这里恒为 false
            StagingEnabled = false,
            TotalReceived = Interlocked.Read(ref _totalReceived),
            AccessControlEvents = Interlocked.Read(ref _accessControlEvents),
            StageFailed = Interlocked.Read(ref _dispatchFailed),
            FallbackDispatched = 0,
            LastEventAt = _lastEventAt,
            Buffered = (int)Math.Max(Interlocked.Read(ref _buffered), 0),
        };

        /// <summary>
        /// 接收一条门禁事件：仅做计数与入队，<b>不做</b>文件或数据库 IO（SDK 回调线程要求快速返回）
        /// </summary>
        public void Ingest(string deviceSn, SnapEventRawInfo info, byte[]? pic, DateTime eventTime)
        {
            Interlocked.Increment(ref _totalReceived);
            Interlocked.Increment(ref _accessControlEvents);
            _lastEventAt = DateTimeOffset.Now;

            if (_channel.Writer.TryWrite(new SnapIngestItem(deviceSn, info, pic, eventTime)))
            {
                Interlocked.Increment(ref _buffered);
            }
        }

        /// <summary>
        /// 后台投递一条事件：抓拍图落最终目录 → 组装 Events → 投递事件管道（队列 → 消费者 → 入库 + 转发）
        /// </summary>
        public void Handle(SnapIngestItem item)
        {
            try
            {
                _dispatcher.Dispatch(item.DeviceSn, item.Info, item.Picture, item.EventTime);
            }
            catch (Exception ex)
            {
                // 投递失败只记警告：回调线程不感知，漏掉的事件由历史对账补齐
                Interlocked.Increment(ref _dispatchFailed);
                _logger.LogWarning(ex, "投递门禁事件失败（设备 {DeviceSn}）", item.DeviceSn);
            }
            finally
            {
                Interlocked.Decrement(ref _buffered);
            }
        }
    }
}
