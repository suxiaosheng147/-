namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 抓拍事件投递服务：从 <see cref="SnapEventIngestService.Reader"/> 取回调投递的原始事件，
    /// 在后台线程完成"抓拍图落最终目录 → 组装 Events → 投递事件管道"
    ///
    /// <para>
    /// SDK 回调线程只做 <c>TryWrite</c>，本服务负责真正的图片与报文处理，
    /// 与参考实现的"回调入内存队列、管道消费"结构一致（原 <c>SnapPendingWriteService</c> 改名而来，
    /// 暂存表 <c>SnapPendingEvents</c> 已删除，这里直接投递事件管道，不再写任何暂存记录）
    /// </para>
    /// </summary>
    public sealed class SnapEventDispatchWorker : BackgroundService
    {
        private readonly SnapEventIngestService _ingest;
        private readonly ILogger<SnapEventDispatchWorker> _logger;

        public SnapEventDispatchWorker(
            SnapEventIngestService ingest,
            ILogger<SnapEventDispatchWorker> logger)
        {
            _ingest = ingest;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 让出启动流程，避免阻塞宿主启动
            await Task.Yield();

            LogHelper.Info("抓拍事件投递已启动：回调只入内存队列，后台落图并投递事件管道（队列 → 消费者 → 入库 + 转发）");

            try
            {
                await foreach (var item in _ingest.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
                {
                    _ingest.Handle(item);
                }
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "抓拍事件投递循环异常");
                LogHelper.Error("抓拍事件投递循环异常：", ex);
            }
        }
    }
}
