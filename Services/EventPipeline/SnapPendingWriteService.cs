namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 抓拍事件写入服务：从 <see cref="SnapEventIngestService.Reader"/> 取回调投递的原始事件，
    /// 在后台线程完成"暂存图写盘 + 写暂存表"（或直接派发）
    ///
    /// <para>
    /// SDK 回调线程只做 <c>TryWrite</c>，本服务负责真正的异步 IO，
    /// 与参考实现的"回调入内存队列、管道消费"结构一致
    /// </para>
    /// </summary>
    public sealed class SnapPendingWriteService : BackgroundService
    {
        private readonly SnapEventIngestService _ingest;
        private readonly ILogger<SnapPendingWriteService> _logger;

        public SnapPendingWriteService(
            SnapEventIngestService ingest,
            ILogger<SnapPendingWriteService> logger)
        {
            _ingest = ingest;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 让出启动流程，避免阻塞宿主启动
            await Task.Yield();

            LogHelper.Info("抓拍事件写入已启动：回调只入内存队列，后台异步写暂存/派发");

            try
            {
                await foreach (var item in _ingest.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
                {
                    await _ingest.HandleAsync(item, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "抓拍事件写入循环异常");
                LogHelper.Error("抓拍事件写入循环异常：", ex);
            }
        }
    }
}
