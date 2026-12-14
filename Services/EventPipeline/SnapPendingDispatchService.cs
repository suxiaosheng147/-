using DahuaMachineDocking.WebApi.Options;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 抓拍暂存派发服务：按 <c>Dahua:SnapPending</c> 配置周期性取出暂存记录，
    /// 用同一行的 <c>InfoJson</c>（事件结构体）与 <c>PicturePath</c>（暂存图片）还原出
    /// 「info + pic」再交给 <see cref="SnapEventDispatcher"/> 完成
    /// "图片落最终目录 → 组装 Events → 入队"
    ///
    /// <para>
    /// 这样 SDK 回调线程只做一次图片写暂存 + 一次 INSERT，不再组装报文、不再做最终落盘；
    /// 失败按 <c>MaxAttempts</c> 重试，超限置 <c>Failed</c> 并留日志（不静默丢事件）
    /// </para>
    /// </summary>
    public sealed class SnapPendingDispatchService : BackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly SnapPendingStore _store;
        private readonly SnapEventDispatcher _dispatcher;
        private readonly SnapPendingOptions _options;
        private readonly ILogger<SnapPendingDispatchService> _logger;

        public SnapPendingDispatchService(
            SnapPendingStore store,
            SnapEventDispatcher dispatcher,
            SnapPendingOptions options,
            ILogger<SnapPendingDispatchService> logger)
        {
            _store = store;
            _dispatcher = dispatcher;
            _options = options;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            if (!_options.Enabled)
            {
                LogHelper.Info("抓拍暂存派发未启用（Dahua:SnapPending:Enabled=false）：回调里直接处理事件");
                return;
            }

            var interval = TimeSpan.FromMilliseconds(Math.Max(_options.PollIntervalMs, 200));

            LogHelper.Info(
                $"抓拍暂存派发已启动：间隔 {interval.TotalMilliseconds:0}ms，批量 {Math.Max(_options.BatchSize, 1)}，" +
                $"暂存目录 {ResolveStagingDirectory()}");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await DispatchBatchAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "抓拍暂存派发异常");
                    LogHelper.Error("抓拍暂存派发异常：", ex);
                }

                try
                {
                    await Task.Delay(interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>取一批待派发记录并逐条处理；返回成功派发条数</summary>
        private async Task<int> DispatchBatchAsync(CancellationToken ct)
        {
            var pending = await _store.DequeueAsync(Math.Max(_options.BatchSize, 1), ct);

            if (pending.Count == 0)
            {
                return 0;
            }

            int done = 0;

            foreach (var record in pending)
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    var raw = JsonSerializer.Deserialize<SnapEventRawInfo>(record.InfoJson, JsonOptions)
                              ?? throw new InvalidOperationException("暂存的事件结构体无法反序列化");

                    byte[]? pic = null;

                    if (!string.IsNullOrWhiteSpace(record.PicturePath))
                    {
                        var fullPath = ResolvePath(record.PicturePath);

                        if (File.Exists(fullPath))
                        {
                            pic = await File.ReadAllBytesAsync(fullPath, ct);
                        }
                        else
                        {
                            // 图片丢了不阻断入库：按"无图事件"处理（eventType 仍是刷卡 198914）
                            _logger.LogWarning("暂存图片不存在，按无图处理：{Path}（记录 {Id}）", fullPath, record.Id);
                        }
                    }

                    var events = _dispatcher.Dispatch(raw.DeviceId, raw.ToSdkInfo(), pic)
                                 ?? throw new InvalidOperationException("组装/投递事件失败（详见日志）");

                    await _store.MarkDoneAsync(
                        record.Id,
                        events.data?.ExtEventPicture,
                        JsonHepler.ToJson(events),
                        ct);

                    TryDeleteStagingFile(record.PicturePath);
                    done++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    bool exhausted = await _store.MarkFailedAsync(record.Id, ex.Message, _options.MaxAttempts, ct);

                    if (exhausted)
                    {
                        LogHelper.Error(
                            $"抓拍暂存派发失败（已达最大尝试次数 {_options.MaxAttempts}）：记录 {record.Id}，设备 {record.DeviceId}：{ex.Message}");
                    }
                    else
                    {
                        LogHelper.Warn($"抓拍暂存派发失败，稍后重试：记录 {record.Id}，设备 {record.DeviceId}：{ex.Message}");
                    }
                }
            }

            if (done > 0)
            {
                _logger.LogDebug("抓拍暂存派发完成：{Done}/{Total} 条", done, pending.Count);
            }

            await _store.CleanupAsync(_options.RetainDays, ct);

            return done;
        }

        /// <summary>暂存目录（相对程序目录）</summary>
        private string ResolveStagingDirectory()
            => Path.GetFullPath(
                string.IsNullOrWhiteSpace(_options.StagingDirectory) ? "./storage/snap-pending/" : _options.StagingDirectory,
                AppContext.BaseDirectory);

        private static string ResolvePath(string path)
            => Path.IsPathFullyQualified(path) ? path : Path.GetFullPath(path, AppContext.BaseDirectory);

        private void TryDeleteStagingFile(string? stagingPath)
        {
            if (string.IsNullOrWhiteSpace(stagingPath))
            {
                return;
            }

            try
            {
                var full = ResolvePath(stagingPath);

                if (File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "删除暂存图片失败：{Path}", stagingPath);
            }
        }
    }
}
