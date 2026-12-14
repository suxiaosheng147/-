using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services.Logging
{
    /// <summary>
    /// 日志目录清理：定期删除超过保留期的应用日志与 SDK 日志。
    ///
    /// <para>
    /// 应用日志由 NLog 按 <c>&lt;日志根目录&gt;/log/&lt;类名&gt;/&lt;yyyy-MM-dd&gt;/&lt;HH&gt;.log</c> 落盘
    /// （宿主日志是 <c>&lt;日志根目录&gt;/log/&lt;yyyy-MM-dd&gt;/app.log</c>），是按天/按小时分文件而非按大小滚动，
    /// 进程长期运行必然持续堆积；这里做兜底，按"最后写入时间"递归删除，不动当天文件。
    /// 另外顺带清理换 NLog 之前的 <c>log4net/</c> 与 <c>log/log_yyyyMMdd/</c> 存量文件。
    /// </para>
    /// </summary>
    public sealed class LogDirectoryCleanupService : BackgroundService
    {
        private readonly DahuaLoggingOptions _options;
        private readonly ILogger<LogDirectoryCleanupService> _logger;

        public LogDirectoryCleanupService(
            DahuaLoggingOptions options,
            ILogger<LogDirectoryCleanupService> logger)
        {
            _options = options;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 先让出宿主启动流程（与其它后台服务一致）
            await Task.Yield();

            var interval = TimeSpan.FromHours(Math.Max(_options.CleanupIntervalHours, 1));

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    CleanOnce();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "日志目录清理失败");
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

        private void CleanOnce()
        {
            var retentionDays = Math.Max(_options.RetentionDays, 1);
            var threshold = DateTime.Now.AddDays(-retentionDays);

            var removed = 0;

            // NLog 业务 / 宿主日志：<日志根目录>/log/<类名>/<yyyy-MM-dd>/<HH>.log
            // 多层目录，必须递归清理
            removed += CleanDirectory(
                Path.Combine(ResolveLogRoot(), "log"),
                threshold,
                "*.log",
                SearchOption.AllDirectories);

            // 换 NLog 之前的 log4net 存量日志（清完自然为空，留着是为了老版本降级时不遗留）
            removed += CleanDirectory(Path.Combine(AppContext.BaseDirectory, "log4net"), threshold, "*.log");

            // 历史 Common.WriteFile 手写的 log/log_yyyyMMdd/<文件名>（改造后已并入 NLog 管道）
            removed += CleanDirectory(
                Path.Combine(AppContext.BaseDirectory, "log"),
                threshold,
                "*.txt",
                SearchOption.AllDirectories);

            // 大华 SDK 原生日志
            removed += CleanDirectory(
                Path.GetFullPath(
                    string.IsNullOrWhiteSpace(_options.SdkLogDirectory) ? "./logs/sdk/" : _options.SdkLogDirectory,
                    AppContext.BaseDirectory),
                threshold,
                "*.log");

            if (removed > 0)
            {
                LogHelper.Info($"日志清理：删除 {removed} 个超过 {retentionDays} 天的日志文件");
            }
        }

        /// <summary>
        /// 日志根目录（与 <c>DahuaLoggingModule</c> 的解析规则保持一致）：
        /// <c>Dahua:Logging:Directory</c> 优先，为空则程序目录下 <c>logs</c>。
        /// </summary>
        private string ResolveLogRoot()
        {
            if (string.IsNullOrWhiteSpace(_options.Directory))
            {
                return Path.Combine(AppContext.BaseDirectory, "logs");
            }

            try
            {
                return Path.GetFullPath(_options.Directory, AppContext.BaseDirectory);
            }
            catch (Exception)
            {
                // 配置非法时不清理（避免误删），由日志模块在启动时打警告
                return Path.Combine(AppContext.BaseDirectory, "logs");
            }
        }

        private int CleanDirectory(
            string directory,
            DateTime threshold,
            string pattern,
            SearchOption option = SearchOption.TopDirectoryOnly)
        {
            if (!Directory.Exists(directory))
            {
                return 0;
            }

            var removed = 0;

            foreach (var file in Directory.EnumerateFiles(directory, pattern, option))
            {
                try
                {
                    // 正在写入的当天文件不动
                    if (File.GetLastWriteTime(file) >= threshold)
                    {
                        continue;
                    }

                    File.Delete(file);
                    removed++;
                }
                catch
                {
                    // 文件被占用等情况：下一轮再试
                }
            }

            return removed;
        }
    }
}
