using DahuaMachineDocking.Repository.Contexts;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Models;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 鉴权库仓储实现（Sqlite / MySql / SqlServer）。
    /// </summary>
    public sealed class ApiClientRepository
        : RepositoryBase<ApiClient, ApiAuthDbContext>, IApiClientRepository
    {
        public ApiClientRepository(IDbContextFactory<ApiAuthDbContext> factory) : base(factory)
        {
        }

        /// <inheritdoc />
        public async Task EnsureSchemaAsync(CancellationToken ct = default)
        {
            await WithContextAsync(async db =>
            {
                await db.Database.EnsureCreatedAsync(ct);
                _ = await db.ApiClients.AsNoTracking().Select(c => c.Id).FirstOrDefaultAsync(ct);
                return 0;
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<ApiClient?> FindByClientIdAsync(string clientId, CancellationToken ct = default)
        {
            var value = (clientId ?? string.Empty).Trim().ToLowerInvariant();

            return WithContextAsync(db =>
                db.ApiClients.FirstOrDefaultAsync(c => c.ClientId.ToLower() == value, ct), ct: ct);
        }

        /// <inheritdoc />
        public Task<ApiClient?> FindByTokenHashAsync(string tokenHash, CancellationToken ct = default)
            => WithContextAsync(db =>
                db.ApiClients.AsNoTracking().FirstOrDefaultAsync(c => c.AccessTokenHash == tokenHash, ct), ct: ct);

        /// <inheritdoc />
        public Task<bool> AnyAsync(CancellationToken ct = default)
            => WithContextAsync(db => db.ApiClients.AnyAsync(ct), ct: ct);

        /// <inheritdoc />
        public Task<IReadOnlyList<ApiClient>> ListAsync(CancellationToken ct = default)
            => WithContextAsync(async db =>
                (IReadOnlyList<ApiClient>)await db.ApiClients.AsNoTracking().OrderBy(c => c.ClientId).ToListAsync(ct),
                ct: ct);

        /// <inheritdoc />
        public new Task AddAsync(ApiClient client, CancellationToken ct = default)
            => base.AddAsync(client, ct);

        /// <inheritdoc />
        public Task<TResult> UpdateClientAsync<TResult>(
            string clientId,
            Func<ApiClient?, TResult> mutate,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var value = (clientId ?? string.Empty).Trim().ToLowerInvariant();
                var client = await db.ApiClients.FirstOrDefaultAsync(c => c.ClientId.ToLower() == value, ct);

                var result = mutate(client);
                await db.SaveChangesAsync(ct);
                return result;
            }, ct: ct);

        /// <inheritdoc />
        public Task<bool> DeleteAsync(string clientId, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var value = (clientId ?? string.Empty).Trim().ToLowerInvariant();
                var client = await db.ApiClients.FirstOrDefaultAsync(c => c.ClientId.ToLower() == value, ct);

                if (client == null)
                {
                    return false;
                }

                db.ApiClients.Remove(client);
                await db.SaveChangesAsync(ct);
                return true;
            }, ct: ct);

        /// <inheritdoc />
        public Task<ApiClientAccessLogPageDto> QueryAccessLogsAsync(
            string? clientId,
            string? ip,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int pageIndex,
            int pageSize,
            CancellationToken ct = default)
        {
            if (pageIndex < 1) pageIndex = 1;
            if (pageSize <= 0) pageSize = 50;
            if (pageSize > 500) pageSize = 500;

            return WithContextAsync(async db =>
            {
                var query = db.AccessLogs.AsNoTracking();

                if (!string.IsNullOrWhiteSpace(clientId))
                {
                    var value = clientId.Trim();
                    query = query.Where(l => l.ClientId == value);
                }

                if (!string.IsNullOrWhiteSpace(ip))
                {
                    var value = ip.Trim();
                    query = query.Where(l => l.Ip == value);
                }

                if (from.HasValue) query = query.Where(l => l.AccessedAt >= from.Value);
                if (to.HasValue) query = query.Where(l => l.AccessedAt <= to.Value);

                var total = await query.LongCountAsync(ct);

                var items = await query
                    .OrderByDescending(l => l.AccessedAt)
                    .ThenByDescending(l => l.Id)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .Select(l => new ApiClientAccessLogDto
                    {
                        Id = l.Id,
                        ClientId = l.ClientId,
                        Ip = l.Ip,
                        Method = l.Method,
                        Path = l.Path,
                        AccessedAt = l.AccessedAt,
                    })
                    .ToListAsync(ct);

                return new ApiClientAccessLogPageDto
                {
                    Total = total,
                    PageIndex = pageIndex,
                    PageSize = pageSize,
                    Items = items,
                };
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<ApiClientAccessIpDto>> QueryAccessIpsAsync(
            string? clientId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int limit = 200,
            CancellationToken ct = default)
        {
            if (limit <= 0) limit = 200;
            if (limit > 1000) limit = 1000;

            return WithContextAsync(async db =>
            {
                var query = db.AccessLogs.AsNoTracking();

                if (!string.IsNullOrWhiteSpace(clientId))
                {
                    var value = clientId.Trim();
                    query = query.Where(l => l.ClientId == value);
                }

                if (from.HasValue) query = query.Where(l => l.AccessedAt >= from.Value);
                if (to.HasValue) query = query.Where(l => l.AccessedAt <= to.Value);

                var rows = await query
                    .GroupBy(l => l.Ip)
                    .Select(g => new
                    {
                        Ip = g.Key,
                        Count = g.LongCount(),
                        FirstAt = g.Min(l => l.AccessedAt),
                        LastAt = g.Max(l => l.AccessedAt),
                    })
                    .OrderByDescending(x => x.LastAt)
                    .Take(limit)
                    .ToListAsync(ct);

                return (IReadOnlyList<ApiClientAccessIpDto>)rows
                    .Select(x => new ApiClientAccessIpDto
                    {
                        Ip = x.Ip,
                        Count = x.Count,
                        FirstAt = x.FirstAt,
                        LastAt = x.LastAt,
                    })
                    .ToList();
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<Dictionary<string, string?>> QueryLastAccessIpsAsync(
            List<string> clientIds,
            CancellationToken ct = default)
        {
            if (clientIds.Count == 0)
            {
                return Task.FromResult(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase));
            }

            return WithContextAsync(async db =>
            {
                // 每个 client 取最近一条日志的 IP（数据量小、仅管理接口用，直接取最近 N 条后本地分组）
                var rows = await db.AccessLogs.AsNoTracking()
                    .Where(l => clientIds.Contains(l.ClientId) && l.Ip != null)
                    .OrderByDescending(l => l.Id)
                    .Take(clientIds.Count * 50)
                    .Select(l => new { l.ClientId, l.Ip })
                    .ToListAsync(ct);

                return rows
                    .GroupBy(l => l.ClientId, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => (string?)g.First().Ip, StringComparer.OrdinalIgnoreCase);
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task RecordAccessAsync(
            int apiClientId,
            string clientId,
            string? ip,
            string? method,
            string? path,
            DateTimeOffset now,
            bool writeLastAccess,
            bool writeLog,
            bool sweep,
            int accessLogRetentionDays,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                if (writeLastAccess)
                {
                    await db.ApiClients
                        .Where(c => c.Id == apiClientId)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(c => c.LastAccessAt, now)
                            .SetProperty(c => c.AccessCount, c => c.AccessCount + 1), ct);
                }

                if (writeLog)
                {
                    db.AccessLogs.Add(new ApiClientAccessLog
                    {
                        ApiClientId = apiClientId,
                        ClientId = clientId,
                        Ip = ip,
                        Method = method,
                        Path = path,
                        AccessedAt = now,
                    });
                }

                if (sweep && accessLogRetentionDays > 0)
                {
                    var threshold = now.AddDays(-accessLogRetentionDays);
                    await db.AccessLogs.Where(l => l.AccessedAt < threshold).ExecuteDeleteAsync(ct);
                }

                if (writeLog)
                {
                    await db.SaveChangesAsync(ct);
                }

                return 0;
            }, ct: ct);
    }
}
