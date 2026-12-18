using DahuaMachineDocking.WebApi.Data.EventStore;
using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 门禁事件库（Sqlite / MySql / SqlServer）。
    ///
    /// <para>
    /// 幂等：写入按 <see cref="AcsEventRecord.DedupHash"/> 唯一索引去重，
    /// 同一条事件被"实时回调 + 历史对账 + 手工补录"各收到一次也只落一行。
    /// </para>
    /// <para>
    /// 本类只负责存取，不含业务判定：事件来源统一由调用方写进 <c>Source</c>，
    /// 转发给下游的报文原文由调用方放进 <c>ForwardPayload</c>。
    /// </para>
    /// </summary>
    public sealed class AcsEventStore
    {
        private readonly IDbContextFactory<AcsEventDbContext> _factory;
        private readonly AcsEventStoreOptions _options;
        private readonly ILogger<AcsEventStore> _logger;

        /// <summary>统计里的时间按配置时区还原（与库里读出的时间显示一致）。</summary>
        private readonly TimeSpan _displayOffset;

        private readonly object _statisticsLock = new();

        private int _schemaReady;
        private long _inserted;
        private long _duplicates;
        private long _failed;
        private DateTimeOffset? _lastStoredAt;
        private string? _lastError;
        private DateTimeOffset? _lastErrorAt;

        public AcsEventStore(
            IDbContextFactory<AcsEventDbContext> factory,
            AcsEventStoreOptions options,
            IOptions<DahuaTimeOptions> timeOptions,
            ILogger<AcsEventStore> logger)
        {
            _factory = factory;
            _options = options;
            _logger = logger;
            _displayOffset = timeOptions.Value.ResolveOffset();
        }

        /// <summary>是否启用落库。</summary>
        public bool IsEnabled => _options.Enabled;

        /// <summary>数据库类型名（Sqlite / MySql / SqlServer）。</summary>
        public string ProviderName => _options.ResolveProvider().ToString();

        /// <summary>表名。</summary>
        public string TableName => string.IsNullOrWhiteSpace(_options.TableName) ? "AcsEvents" : _options.TableName.Trim();

        /// <summary>表结构是否已就绪。</summary>
        public bool IsSchemaReady => Volatile.Read(ref _schemaReady) == 1;

        /// <summary>表结构错误（未就绪时给出原因）。</summary>
        public string? SchemaError { get; private set; }

        /// <summary>建库建表；<c>AutoCreate=false</c> 时只做一次连通性与表存在性检查。</summary>
        public async Task<bool> EnsureCreatedAsync(CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                SchemaError = "事件库未启用（Dahua:EventStore:Enabled=false）";
                return false;
            }

            try
            {
                await using var db = await _factory.CreateDbContextAsync(ct);

                if (_options.AutoCreate)
                {
                    await db.Database.EnsureCreatedAsync(ct);

                    // EnsureCreated 只建表、不补列：老库需要补上新增的 Major/Minor 两列
                    await EnsureMajorMinorColumnsAsync(db, ct);
                }

                // 建表后做一次真实查询，确认表真的可用（AutoCreate=false 时也是这里发现缺表）
                _ = await db.Events.AsNoTracking().Select(e => e.Id).FirstOrDefaultAsync(ct);

                Interlocked.Exchange(ref _schemaReady, 1);
                SchemaError = null;
                LogHelper.Info($"事件存储已就绪：{ProviderName} / {TableName}");
                return true;
            }
            catch (Exception ex)
            {
                SchemaError = ex.Message;
                Interlocked.Exchange(ref _schemaReady, 0);
                _logger.LogError(ex, "事件库初始化失败：{Provider}", ProviderName);
                LogHelper.Error($"事件库初始化失败（{ProviderName}）：", ex);
                return false;
            }
        }

        /// <summary>
        /// 老库补列（幂等）：EnsureCreated 对已存在的表不会加列，列已存在时忽略异常。
        /// 语句按 provider 生成（SQL Server 的 ADD COLUMN 不带 COLUMN 关键字）。
        /// </summary>
        private async Task EnsureMajorMinorColumnsAsync(AcsEventDbContext db, CancellationToken ct)
        {
            var isSqlServer = db.Database.IsSqlServer();
            var isMySql = db.Database.IsMySql();
            var table = TableName;

            var majorType = isSqlServer ? "INT NOT NULL DEFAULT 0" : "INTEGER NOT NULL DEFAULT 0";

            var statements = new[]
            {
                isSqlServer
                    ? $"ALTER TABLE [{table}] ADD [Major] {majorType}"
                    : isMySql
                        ? $"ALTER TABLE `{table}` ADD COLUMN `Major` INT NOT NULL DEFAULT 0"
                        : $"ALTER TABLE \"{table}\" ADD COLUMN \"Major\" INTEGER NOT NULL DEFAULT 0",
                isSqlServer
                    ? $"ALTER TABLE [{table}] ADD [Minor] {majorType}"
                    : isMySql
                        ? $"ALTER TABLE `{table}` ADD COLUMN `Minor` INT NOT NULL DEFAULT 0"
                        : $"ALTER TABLE \"{table}\" ADD COLUMN \"Minor\" INTEGER NOT NULL DEFAULT 0",
            };

            foreach (var sql in statements)
            {
                try
                {
                    await db.Database.ExecuteSqlRawAsync(sql, ct);
                    LogHelper.Info($"事件库老表已补列：{table}.{sql}");
                }
                catch
                {
                    // 列已存在（含刚建好的新库）—— 忽略
                }
            }
        }

        /// <summary>
        /// 批量写入（按去重键幂等）。
        /// 返回本次<b>真正新增</b>的去重键集合，供上层判断是否需要转发。
        /// </summary>
        public async Task<AcsEventWriteResult> AddBatchAsync(
            IReadOnlyList<AcsEventRecord> records,
            CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                // 事件库未启用时不阻断消费（不重试、不进死信），仅记录原因
                return new AcsEventWriteResult(0, records.Count, true, "事件库未启用");
            }

            if (records.Count == 0)
            {
                return new AcsEventWriteResult(0, 0, true, null, new HashSet<string>());
            }

            try
            {
                await using var db = await _factory.CreateDbContextAsync(ct);

                var hashes = records
                    .Select(r => r.DedupHash)
                    .Where(h => !string.IsNullOrEmpty(h))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                var existing = new HashSet<string>(StringComparer.Ordinal);

                // 分批查询：SQLite 单条语句的参数上限是 999，一次性 Contains 大批量会炸
                foreach (var chunk in hashes.Chunk(400))
                {
                    var rows = await db.Events
                        .AsNoTracking()
                        .Where(e => chunk.Contains(e.DedupHash))
                        .Select(e => e.DedupHash)
                        .ToListAsync(ct);

                    foreach (var row in rows)
                    {
                        existing.Add(row);
                    }
                }

                var existingSet = existing;
                var insertedKeys = new HashSet<string>(StringComparer.Ordinal);
                var now = DateTimeOffset.UtcNow;
                int skipped = 0;

                foreach (var record in records)
                {
                    if (string.IsNullOrEmpty(record.DedupHash) ||
                        existingSet.Contains(record.DedupHash) ||
                        !insertedKeys.Add(record.DedupKey))
                    {
                        skipped++;
                        continue;
                    }

                    // 报文落库策略在此统一生效（回调 / 对账 / 手工补录三条通道都经过这里）
                    ApplyPayloadPolicy(record);

                    record.StoredAt = now;
                    db.Events.Add(record);
                }

                if (insertedKeys.Count > 0)
                {
                    await db.SaveChangesAsync(ct);
                }

                Interlocked.Add(ref _inserted, insertedKeys.Count);
                Interlocked.Add(ref _duplicates, skipped);

                if (insertedKeys.Count > 0)
                {
                    lock (_statisticsLock)
                    {
                        _lastStoredAt = now;
                    }
                }

                return new AcsEventWriteResult(insertedKeys.Count, skipped, true, null, insertedKeys);
            }
            catch (Exception ex)
            {
                Interlocked.Add(ref _failed, records.Count);
                RecordError(ex);

                _logger.LogError(ex, "事件入库失败，{Count} 条", records.Count);
                LogHelper.Error("事件入库失败：", ex);

                return new AcsEventWriteResult(0, records.Count, false, ex.Message);
            }
        }

        /// <summary>按条件查询（返回当前页与总数）。</summary>
        public async Task<(IReadOnlyList<AcsEventRecord> Items, long Total)> QueryAsync(
            Models.EventStore.AcsEventQuery query,
            CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);

            IQueryable<AcsEventRecord> q = db.Events.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(query.DeviceId))
            {
                var deviceId = query.DeviceId.Trim();
                q = q.Where(e => e.DeviceId.Contains(deviceId));
            }

            if (query.ChannelId.HasValue)
            {
                q = q.Where(e => e.ChannelId == query.ChannelId.Value);
            }

            if (query.OpenMethod.HasValue)
            {
                q = q.Where(e => e.OpenMethod == query.OpenMethod.Value);
            }

            if (query.Direction.HasValue)
            {
                q = q.Where(e => e.Direction == query.Direction.Value);
            }

            if (query.Status.HasValue)
            {
                q = q.Where(e => e.Status == query.Status.Value);
            }

            if (query.ErrorCode.HasValue)
            {
                q = q.Where(e => e.ErrorCode == query.ErrorCode.Value);
            }

            if (query.Major.HasValue)
            {
                q = q.Where(e => e.Major == query.Major.Value);
            }

            if (query.Minor.HasValue)
            {
                q = q.Where(e => e.Minor == query.Minor.Value);
            }

            if (!string.IsNullOrWhiteSpace(query.EventType))
            {
                var eventType = query.EventType.Trim();
                q = q.Where(e => e.EventType != null && e.EventType.Contains(eventType));
            }

            if (!string.IsNullOrWhiteSpace(query.Source))
            {
                var source = query.Source.Trim();
                q = q.Where(e => e.Source == source);
            }

            if (!string.IsNullOrWhiteSpace(query.UserId))
            {
                var userId = query.UserId.Trim();
                q = q.Where(e => e.UserId == userId);
            }

            if (!string.IsNullOrWhiteSpace(query.CardNo))
            {
                var cardNo = query.CardNo.Trim();
                q = q.Where(e => e.CardNo == cardNo);
            }

            if (query.From.HasValue)
            {
                q = q.Where(e => e.EventTime >= query.From.Value);
            }

            if (query.To.HasValue)
            {
                q = q.Where(e => e.EventTime <= query.To.Value);
            }

            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                var keyword = query.Keyword.Trim();
                q = q.Where(e => e.Payload != null && e.Payload.Contains(keyword));
            }

            var total = await q.LongCountAsync(ct);

            var limit = query.Limit <= 0 ? 100 : Math.Min(query.Limit, 1000);
            var offset = Math.Max(query.Offset, 0);

            q = query.OrderAscending
                ? q.OrderBy(e => e.EventTime).ThenBy(e => e.Id)
                : q.OrderByDescending(e => e.EventTime).ThenByDescending(e => e.Id);

            var items = await q.Skip(offset).Take(limit).ToListAsync(ct);

            return (items, total);
        }

        /// <summary>按主键查询单条事件。</summary>
        public async Task<AcsEventRecord?> GetByIdAsync(long id, CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);

            return await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        }

        /// <summary>维度分布（设备 / 来源 / 通道 / 开门方式 / 进出 / 失败操作码）</summary>
        public async Task<AcsEventFacets> GetFacetsAsync(int limit = 50, CancellationToken ct = default)
        {
            if (limit <= 0) limit = 50;
            if (limit > 200) limit = 200;

            await using var db = await _factory.CreateDbContextAsync(ct);

            var devices = await db.Events.AsNoTracking()
                .GroupBy(e => e.DeviceId)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var sources = await db.Events.AsNoTracking()
                .GroupBy(e => e.Source)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var channels = await db.Events.AsNoTracking()
                .GroupBy(e => e.ChannelId)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var openMethods = await db.Events.AsNoTracking()
                .GroupBy(e => e.OpenMethod)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var directions = await db.Events.AsNoTracking()
                .GroupBy(e => e.Direction)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var majors = await db.Events.AsNoTracking()
                .GroupBy(e => e.Major)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var minors = await db.Events.AsNoTracking()
                .GroupBy(e => e.Minor)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            var errorCodes = await db.Events.AsNoTracking()
                .Where(e => e.Status == false)
                .GroupBy(e => e.ErrorCode)
                .Select(g => new { Value = g.Key, Count = g.LongCount() })
                .OrderByDescending(x => x.Count)
                .Take(limit)
                .ToListAsync(ct);

            return new AcsEventFacets
            {
                Devices = devices.Select(x => new AcsEventFacetItem(x.Value, x.Count)).ToList(),
                Sources = sources.Select(x => new AcsEventFacetItem(x.Value, x.Count)).ToList(),
                Channels = channels.Select(x => new AcsEventFacetItem(x.Value.ToString(), x.Count)).ToList(),
                OpenMethods = openMethods.Select(x => new AcsEventFacetItem(x.Value.ToString(), x.Count)).ToList(),
                Directions = directions.Select(x => new AcsEventFacetItem(x.Value.ToString(), x.Count)).ToList(),
                Majors = majors.Select(x => new AcsEventFacetItem(x.Value.ToString(), x.Count)).ToList(),
                Minors = minors.Select(x => new AcsEventFacetItem(x.Value.ToString(), x.Count)).ToList(),
                ErrorCodes = errorCodes.Select(x => new AcsEventFacetItem(x.Value.ToString(), x.Count)).ToList(),
            };
        }

        /// <summary>事件库统计。</summary>
        public async Task<AcsEventStoreStatistics> GetStatisticsAsync(CancellationToken ct = default)
        {
            long? totalRows = null;
            string? queryError = null;

            if (IsEnabled && IsSchemaReady)
            {
                try
                {
                    await using var db = await _factory.CreateDbContextAsync(ct);
                    totalRows = await db.Events.LongCountAsync(ct);
                }
                catch (Exception ex)
                {
                    queryError = ex.Message;
                }
            }

            lock (_statisticsLock)
            {
                return new AcsEventStoreStatistics
                {
                    Enabled = IsEnabled,
                    Provider = ProviderName,
                    TableName = TableName,
                    SchemaReady = IsSchemaReady,
                    SchemaError = SchemaError,
                    Inserted = Interlocked.Read(ref _inserted),
                    Duplicates = Interlocked.Read(ref _duplicates),
                    Failed = Interlocked.Read(ref _failed),
                    TotalRows = totalRows,
                    LastStoredAt = _lastStoredAt?.ToOffset(_displayOffset),
                    LastError = queryError ?? _lastError,
                    LastErrorAt = _lastErrorAt?.ToOffset(_displayOffset),
                };
            }
        }

        /// <summary>删除早于阈值的记录，返回删除条数。</summary>
        public async Task<int> DeleteOlderThanAsync(DateTimeOffset threshold, CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);

            return await db.Events.Where(e => e.EventTime < threshold).ExecuteDeleteAsync(ct);
        }

        /// <summary>计算去重哈希（SHA-256，十六进制小写）。</summary>
        public static string ComputeDedupHash(string dedupKey)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(dedupKey ?? string.Empty));

            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        /// <summary>
        /// 报文落库策略：<c>EventStore:StorePayload=false</c> 时不落报文；
        /// 超过 <c>EventStore:MaxPayloadBytes</c> 时按字符截断并标记 <see cref="AcsEventRecord.PayloadTruncated"/>。
        /// </summary>
        private void ApplyPayloadPolicy(AcsEventRecord record)
        {
            if (!_options.StorePayload)
            {
                record.Payload = null;
                record.PayloadBytes = 0;
                record.PayloadTruncated = false;
                return;
            }

            if (string.IsNullOrEmpty(record.Payload))
            {
                record.PayloadBytes = 0;
                record.PayloadTruncated = false;
                return;
            }

            var maxBytes = Math.Max(_options.MaxPayloadBytes, 1024);
            var bytes = Encoding.UTF8.GetByteCount(record.Payload);

            if (bytes <= maxBytes)
            {
                record.PayloadBytes = bytes;
                record.PayloadTruncated = false;
                return;
            }

            // 按字符比例截断，避免切断代理对
            var keep = Math.Max(1, record.Payload.Length * maxBytes / bytes);

            record.Payload = record.Payload[..Math.Min(keep, record.Payload.Length)];
            record.PayloadBytes = Encoding.UTF8.GetByteCount(record.Payload);
            record.PayloadTruncated = true;
        }

        private void RecordError(Exception ex)
        {
            lock (_statisticsLock)
            {
                _lastError = ex.Message;
                _lastErrorAt = DateTimeOffset.UtcNow;
            }
        }
    }
}
