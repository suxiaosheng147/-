using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 媒体目录清理：抓拍图按"保留天数 + 总容量上限"两道闸门清理。
    ///
    /// <para>
    /// 目录约定沿用改造前：<c>{Settings:PicturePath}\{设备SN}\{yyyyMMdd}\*.jpg</c>。
    /// 以<b>日期目录</b>为最小删除单位（整组删），避免把同一天的部分图片删掉导致事件记录指向空文件。
    /// </para>
    /// </summary>
    public sealed class MediaDirectoryCleanupService : BackgroundService
    {
        private readonly MediaCleanupOptions _options;
        private readonly Settings _settings;
        private readonly ILogger<MediaDirectoryCleanupService> _logger;

        public MediaDirectoryCleanupService(
            MediaCleanupOptions options,
            Settings settings,
            ILogger<MediaDirectoryCleanupService> logger)
        {
            _options = options;
            _settings = settings;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            if (!_options.Enabled)
            {
                LogHelper.Info("媒体目录清理未启用（Dahua:MediaCleanup:Enabled=false）");
                return;
            }

            var interval = TimeSpan.FromHours(Math.Max(_options.CleanupIntervalHours, 1));
            LogHelper.Info($"媒体目录清理已启用：保留 {_options.RetentionDays} 天，" +
                           $"容量上限 {(_options.MaxBytes > 0 ? $"{_options.MaxBytes / 1024 / 1024} MB" : "不限")}，" +
                           $"每 {interval.TotalHours:0} 小时执行");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    CleanOnce();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "媒体目录清理失败");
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
            foreach (var root in ResolveDirectories())
            {
                if (!System.IO.Directory.Exists(root))
                {
                    continue;
                }

                var dayDirectories = CollectDayDirectories(root);
                if (dayDirectories.Count == 0)
                {
                    continue;
                }

                var removedDirectories = 0;
                long removedBytes = 0;

                // 1) 保留天数：整组删除过期的日期目录
                var threshold = DateTime.Now.AddDays(-Math.Max(_options.RetentionDays, 1));

                foreach (var day in dayDirectories)
                {
                    if (day.LastWriteTime >= threshold)
                    {
                        continue;
                    }

                    if (TryDeleteDirectory(day.Path, out var bytes))
                    {
                        removedDirectories++;
                        removedBytes += bytes;
                    }
                }

                // 2) 容量上限：仍超限时，从最旧的日期目录开始删
                if (_options.MaxBytes > 0)
                {
                    var total = dayDirectories
                        .Where(day => System.IO.Directory.Exists(day.Path))
                        .Sum(day => day.Bytes);

                    foreach (var day in dayDirectories.OrderBy(day => day.LastWriteTime))
                    {
                        if (total <= _options.MaxBytes)
                        {
                            break;
                        }

                        if (!System.IO.Directory.Exists(day.Path))
                        {
                            continue;
                        }

                        var size = day.Bytes;

                        if (TryDeleteDirectory(day.Path, out var deletedBytes))
                        {
                            removedDirectories++;
                            removedBytes += deletedBytes;
                            total -= size;
                        }
                    }
                }

                if (removedDirectories > 0)
                {
                    LogHelper.Info($"媒体目录清理：{root} 删除 {removedDirectories} 个日期目录（{removedBytes / 1024 / 1024} MB）");
                }
            }
        }

        /// <summary>解析待清理目录：优先配置列表，留空时用抓拍图根目录。</summary>
        private List<string> ResolveDirectories()
        {
            var configured = _options.Directories
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => Path.GetFullPath(path.Trim(), AppContext.BaseDirectory))
                .ToList();

            if (configured.Count > 0)
            {
                return configured;
            }

            var picturePath = _settings.PicturePath;

            return string.IsNullOrWhiteSpace(picturePath)
                ? new List<string>()
                : new List<string> { Path.GetFullPath(picturePath.Trim(), AppContext.BaseDirectory) };
        }

        /// <summary>
        /// 收集"日期目录"（形如 yyyyMMdd 的目录），带上其最后写入时间与占用空间。
        /// 只认日期目录，避免误删人工放进去的其他文件。
        /// </summary>
        private static List<(string Path, DateTime LastWriteTime, long Bytes)> CollectDayDirectories(string root)
        {
            var result = new List<(string Path, DateTime LastWriteTime, long Bytes)>();

            IEnumerable<string> directories;

            try
            {
                directories = System.IO.Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).ToList();
            }
            catch
            {
                return result;
            }

            foreach (var directory in directories)
            {
                var name = Path.GetFileName(directory);

                if (name.Length != 8 || !name.All(char.IsDigit))
                {
                    continue;
                }

                try
                {
                    var bytes = System.IO.Directory
                        .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                        .Sum(file => new FileInfo(file).Length);

                    result.Add((directory, System.IO.Directory.GetLastWriteTime(directory), bytes));
                }
                catch
                {
                    // 目录被占用 / 权限不足：跳过
                }
            }

            return result;
        }

        private bool TryDeleteDirectory(string path, out long bytes)
        {
            bytes = 0;

            try
            {
                bytes = System.IO.Directory
                    .EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Sum(file => new FileInfo(file).Length);

                System.IO.Directory.Delete(path, recursive: true);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "删除媒体目录失败：{Path}", path);
                return false;
            }
        }
    }
}
