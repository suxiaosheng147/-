using DahuaMachineDocking.WebApi.Options;
using System.Text;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件落盘缓冲（Spool）：队列不可用 / 回调线程来不及时，把事件信封写成 jsonl 文件，
    /// 恢复后由消费者重放，保证事件不丢。
    ///
    /// <para>
    /// 文件按天聚合：<c>{SpoolDirectory}/{yyyyMMdd}.jsonl</c>，一行一条信封。
    /// 重放成功后删除文件；中途失败则保留，下次整体重放（入库按去重键幂等，不会重复落行）。
    /// </para>
    /// </summary>
    public sealed class AcsEventSpool
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly AcsEventQueueOptions _options;
        private readonly ILogger<AcsEventSpool> _logger;
        private readonly SemaphoreSlim _writeLock = new(1, 1);

        private long _spooled;
        private long _replayed;

        public AcsEventSpool(AcsEventQueueOptions options, ILogger<AcsEventSpool> logger)
        {
            _options = options;
            _logger = logger;
        }

        /// <summary>累计落盘条数。</summary>
        public long TotalSpooled => Interlocked.Read(ref _spooled);

        /// <summary>累计重放条数。</summary>
        public long TotalReplayed => Interlocked.Read(ref _replayed);

        /// <summary>Spool 目录（绝对路径）。</summary>
        public string Directory => Path.GetFullPath(
            string.IsNullOrWhiteSpace(_options.SpoolDirectory) ? "./logs/dahua-queue/spool/" : _options.SpoolDirectory,
            AppContext.BaseDirectory);

        /// <summary>把一条事件写入 Spool。</summary>
        public async Task<bool> WriteAsync(AcsEventEnvelope envelope, CancellationToken ct = default)
        {
            try
            {
                var directory = Directory;
                System.IO.Directory.CreateDirectory(directory);

                var file = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd}.jsonl");
                var line = JsonSerializer.Serialize(envelope, JsonOptions) + Environment.NewLine;

                await _writeLock.WaitAsync(ct);
                try
                {
                    await File.AppendAllTextAsync(file, line, Encoding.UTF8, ct);
                }
                finally
                {
                    _writeLock.Release();
                }

                Interlocked.Increment(ref _spooled);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "事件落盘失败：{DeviceId}/{EventSerialNo}", envelope.DeviceId, envelope.EventSerialNo);
                LogHelper.Error("事件落盘失败：", ex);
                return false;
            }
        }

        /// <summary>
        /// 清理过期的 Spool 文件（按最后写入时间），返回（删除文件数, 释放字节数）。
        /// 当天的文件一定保留（可能还有未消费事件）。
        /// </summary>
        public Task<(int Files, long Bytes)> CleanupAsync(int retentionDays, CancellationToken ct = default)
        {
            var directory = Directory;

            if (!System.IO.Directory.Exists(directory))
            {
                return Task.FromResult((0, 0L));
            }

            var threshold = DateTime.Now.AddDays(-Math.Max(retentionDays, 1));
            var files = 0;
            long bytes = 0;

            foreach (var file in System.IO.Directory.EnumerateFiles(directory, "*.jsonl", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var info = new FileInfo(file);

                    if (info.LastWriteTime >= threshold)
                    {
                        continue;
                    }

                    bytes += info.Length;
                    info.Delete();
                    files++;
                }
                catch
                {
                    // 文件被占用：下一轮再试
                }
            }

            return Task.FromResult((files, bytes));
        }

        /// <summary>
        /// 重放最近 <paramref name="days"/> 天的 Spool 文件。
        /// <paramref name="publish"/> 返回 true 表示已成功投递（继续下一条）。
        /// </summary>
        public async Task<int> ReplayAsync(
            Func<AcsEventEnvelope, CancellationToken, Task<bool>> publish,
            int days,
            CancellationToken ct = default)
        {
            var directory = Directory;
            if (!System.IO.Directory.Exists(directory))
            {
                return 0;
            }

            if (days <= 0)
            {
                days = 1;
            }

            var from = DateTime.Today.AddDays(-(days - 1));
            var files = System.IO.Directory
                .EnumerateFiles(directory, "*.jsonl", SearchOption.TopDirectoryOnly)
                .Where(path => File.GetLastWriteTime(path) >= from)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToList();

            var replayed = 0;

            foreach (var file in files)
            {
                var ok = true;

                string[] lines;
                try
                {
                    lines = await File.ReadAllLinesAsync(file, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "读取 Spool 文件失败：{File}", file);
                    continue;
                }

                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    AcsEventEnvelope? envelope;
                    try
                    {
                        envelope = JsonSerializer.Deserialize<AcsEventEnvelope>(line, JsonOptions);
                    }
                    catch (JsonException)
                    {
                        continue;
                    }

                    if (envelope == null)
                    {
                        continue;
                    }

                    if (await publish(envelope, ct))
                    {
                        replayed++;
                    }
                    else
                    {
                        // 队列仍不可用：保留文件，下一轮再来（入库幂等，重复投递无副作用）
                        ok = false;
                        break;
                    }
                }

                if (ok)
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "删除已重放文件失败：{File}", file);
                    }
                }
                else
                {
                    break;
                }
            }

            if (replayed > 0)
            {
                Interlocked.Add(ref _replayed, replayed);
                LogHelper.Info($"Spool 重放完成：{replayed} 条");
            }

            return replayed;
        }
    }
}
