using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using NetSDKCS;
using System.Threading.Channels;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>回调投递的一条原始事件（只在内存里传递，由后台写入暂存表）</summary>
    /// <param name="DeviceSn">设备标识</param>
    /// <param name="RawInfo">事件结构体快照</param>
    /// <param name="Picture">抓拍图字节（无图为 null）</param>
    public sealed record SnapIngestItem(string DeviceSn, SnapEventRawInfo RawInfo, byte[]? Picture);

    /// <summary>
    /// 抓拍事件的统一入口（回调只投递，解析/入库在这里）
    ///
    /// <para>
    /// 回调只把事件写入内存队列（<see cref="Ingest"/>，不做文件与数据库 IO），
    /// 由 <see cref="SnapPendingWriteService"/> 在后台线程真正落盘与入库；
    /// 暂存失败时记警告并退回同步派发，事件不会静默丢失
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

        private readonly SnapPendingStore _store;
        private readonly SnapEventDispatcher _dispatcher;
        private readonly SnapPendingOptions _options;
        private readonly ILogger<SnapEventIngestService> _logger;

        private long _totalReceived;
        private long _accessControlEvents;
        private long _stageFailed;
        private long _fallbackDispatched;
        private long _buffered;
        private DateTimeOffset? _lastEventAt;

        public SnapEventIngestService(
            SnapPendingStore store,
            SnapEventDispatcher dispatcher,
            SnapPendingOptions options,
            ILogger<SnapEventIngestService> logger)
        {
            _store = store;
            _dispatcher = dispatcher;
            _options = options;
            _logger = logger;
        }

        /// <summary>内存队列读取端（后台写入服务消费）</summary>
        public ChannelReader<SnapIngestItem> Reader => _channel.Reader;

        /// <summary>回调入口计数与状态</summary>
        public SnapEventIngestStatus GetStatus() => new()
        {
            StagingEnabled = _options.Enabled,
            TotalReceived = Interlocked.Read(ref _totalReceived),
            AccessControlEvents = Interlocked.Read(ref _accessControlEvents),
            StageFailed = Interlocked.Read(ref _stageFailed),
            FallbackDispatched = Interlocked.Read(ref _fallbackDispatched),
            LastEventAt = _lastEventAt,
            Buffered = (int)Math.Max(Interlocked.Read(ref _buffered), 0),
        };

        /// <summary>
        /// 接收一条门禁事件：仅做计数与入队，<b>不做</b>文件或数据库 IO（SDK 回调线程要求快速返回）
        /// </summary>
        public void Ingest(string deviceSn, NET_DEV_EVENT_ACCESS_CTL_INFO info, byte[]? pic)
        {
            Interlocked.Increment(ref _totalReceived);
            Interlocked.Increment(ref _accessControlEvents);
            _lastEventAt = DateTimeOffset.Now;

            if (_channel.Writer.TryWrite(new SnapIngestItem(deviceSn, SnapEventRawInfo.From(deviceSn, info), pic)))
            {
                Interlocked.Increment(ref _buffered);
            }
        }

        /// <summary>
        /// 后台写入一条事件：暂存开启时落"info 快照 + 暂存图"，关闭时直接派发；
        /// 失败记警告并退回同步派发
        /// </summary>
        public async Task HandleAsync(SnapIngestItem item, CancellationToken cancellationToken)
        {
            try
            {                if (!_options.Enabled)
                {
                    _dispatcher.Dispatch(item.DeviceSn, item.RawInfo.ToSdkInfo(), item.Picture);
                    return;
                }

                string? stagingPath = null;
                int pictureBytes = 0;

                if (item.Picture is { Length: > 0 })
                {
                    string directory = ResolveStagingDirectory();
                    Directory.CreateDirectory(directory);

                    string fileName = $"{item.DeviceSn}_{DateTime.Now:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.jpg";
                    string fullPath = Path.Combine(directory, fileName);

                    await File.WriteAllBytesAsync(fullPath, item.Picture, cancellationToken).ConfigureAwait(false);

                    stagingPath = Path.GetRelativePath(AppContext.BaseDirectory, fullPath);
                    pictureBytes = item.Picture.Length;
                }

                await _store.AddAsync(
                    new SnapPendingEvent
                    {
                        DeviceId = item.DeviceSn,
                        InfoJson = JsonHepler.ToJson(item.RawInfo),
                        PicturePath = stagingPath,
                        PictureBytes = pictureBytes,
                        Status = SnapPendingStatus.Pending,
                        ReceivedAt = DateTimeOffset.Now,
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _stageFailed);
                _logger.LogWarning(ex, "处理报警事件失败（设备 {DeviceSn}），改为同步处理", item.DeviceSn);

                try
                {
                    _dispatcher.Dispatch(item.DeviceSn, item.RawInfo.ToSdkInfo(), item.Picture);
                    Interlocked.Increment(ref _fallbackDispatched);
                }
                catch (Exception fallbackEx)
                {
                    _logger.LogWarning(fallbackEx, "同步处理报警事件同样失败（设备 {DeviceSn}）", item.DeviceSn);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _buffered);
            }
        }

        /// <summary>暂存图片目录（相对程序目录）</summary>
        private string ResolveStagingDirectory()
            => Path.GetFullPath(
                string.IsNullOrWhiteSpace(_options.StagingDirectory) ? "./storage/snap-pending/" : _options.StagingDirectory,
                AppContext.BaseDirectory);
    }
}
