using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// Spool 目录清理：删除超过保留期的落盘事件文件（<c>*.jsonl</c>）。
    ///
    /// <para>
    /// Spool 文件只在"启动重放成功"时删除；如果队列长期不可用（或反复重放失败），
    /// 目录会持续增长。这里按最后写入时间兜底清理，避免磁盘被历史落盘文件占满。
    /// </para>
    /// <para>
    /// 清理只针对"过期"文件；当天文件一定保留（可能还有未消费事件）。
    /// </para>
    /// </summary>
    public sealed class SpoolCleanupService : BackgroundService
    {
        private readonly AcsEventQueueOptions _options;
        private readonly AcsEventSpool _spool;
        private readonly ILogger<SpoolCleanupService> _logger;

        public SpoolCleanupService(
            AcsEventQueueOptions options,
            AcsEventSpool spool,
            ILogger<SpoolCleanupService> logger)
        {
            _options = options;
            _spool = spool;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            if (_options.SpoolRetentionDays <= 0)
            {
                LogHelper.Info("Spool 清理未启用（Dahua:EventQueue:SpoolRetentionDays<=0）");
                return;
            }

            var interval = TimeSpan.FromHours(6);
            LogHelper.Info($"Spool 清理已启用：保留 {_options.SpoolRetentionDays} 天，每 {interval.TotalHours:0} 小时执行");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var (files, bytes) = await _spool.CleanupAsync(_options.SpoolRetentionDays, stoppingToken);

                    if (files > 0)
                    {
                        LogHelper.Info($"Spool 清理：删除 {files} 个过期文件（{bytes / 1024} KB）");
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Spool 清理失败");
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
    }
}
