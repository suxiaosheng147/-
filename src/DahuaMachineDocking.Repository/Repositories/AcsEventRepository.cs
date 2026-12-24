using DahuaMachineDocking.Repository.Contexts;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Models;
using DahuaMachineDocking.Repository.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 门禁事件库仓储实现（Sqlite / MySql / SqlServer）。
    /// </summary>
    public sealed class AcsEventRepository
        : RepositoryBase<AcsEventRecord, AcsEventDbContext>, IAcsEventRepository
    {
        private readonly AcsEventStoreOptions _options;
        private readonly ILogger<AcsEventRepository> _logger;

        public AcsEventRepository(
            IDbContextFactory<AcsEventDbContext> factory,
            AcsEventStoreOptions options,
            ILogger<AcsEventRepository> logger) : base(factory)
        {
            _options = options;
            _logger = logger;
        }

        /// <summary>表名（配置可覆盖）。</summary>
        public string TableName => string.IsNullOrWhiteSpace(_options.TableName) ? "AcsEvents" : _options.TableName.Trim();

        /// <inheritdoc />
        public async Task EnsureSchemaAsync(CancellationToken ct = default)
        {
            await WithContextAsync(async db =>
            {
                if (_options.AutoCreate)
                {
                    await db.Database.EnsureCreatedAsync(ct);

                    // EnsureCreated 只建表、不补列：老库需要补上新增的 Major/Minor 两列
                    await EnsureMajorMinorColumnsAsync(db, ct);
                }

                // 建表后做一次真实查询，确认表真的可用（AutoCreate=false 时也是这里发现缺表）
                _ = await db.Events.AsNoTracking().Select(e => e.Id).FirstOrDefaultAsync(ct);
                return 0;
            }, ct: ct);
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
                    _logger.LogInformation("事件库老表已补列：{Table}.{Sql}", table, sql);
                }
                catch
                {
                    // 列已存在（含刚建好的新库）—— 忽略
                }
            }
        }

        /// <inheritdoc />
        public Task<HashSet<string>> GetExistingDedupHashesAsync(
            IReadOnlyCollection<string> hashes,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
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

                return existing;
            }, ct: ct);

        /// <inheritdoc />
        public Task InsertBatchAsync(IReadOnlyList<AcsEventRecord> records, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                db.Events.AddRange(records);
                await db.SaveChangesAsync(ct);
                return 0;
            }, ct: ct);

        /// <inheritdoc />
        public Task<(IReadOnlyList<AcsEventRecord> Items, long Total)> QueryAsync(
            AcsEventQuery query,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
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

                return ((IReadOnlyList<AcsEventRecord>)items, total);
            }, ct: ct);

        /// <inheritdoc />
        public Task<AcsEventRecord?> GetByIdAsync(long id, CancellationToken ct = default)
            => FindAsync(e => e.Id == id, asNoTracking: true, ct: ct);

        /// <inheritdoc />
        public Task<AcsEventFacets> GetFacetsAsync(int limit = 50, CancellationToken ct = default)
        {
            if (limit <= 0) limit = 50;
            if (limit > 200) limit = 200;

            return WithContextAsync(async db =>
            {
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
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<long> CountAsync(CancellationToken ct = default)
            => WithContextAsync(db => db.Events.LongCountAsync(ct), ct: ct);

        /// <inheritdoc />
        public Task<int> DeleteOlderThanAsync(DateTimeOffset threshold, CancellationToken ct = default)
            => WithContextAsync(db => db.Events.Where(e => e.EventTime < threshold).ExecuteDeleteAsync(ct), ct: ct);
    }
}
