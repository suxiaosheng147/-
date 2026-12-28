using DahuaMachineDocking.Repository.Contexts;
using DahuaMachineDocking.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// KrSetting 平台回执库契约（KR 平台独有，独立于通用 <see cref="IDeviceTaskRepository"/>）。
    /// </summary>
    public interface IKrPlatformReceiptRepository
    {
        /// <summary>建表（幂等）。</summary>
        Task EnsureSchemaAsync(CancellationToken ct = default);

        /// <summary>占位登记一条待回执记录；同 <see cref="KrPlatformReceipt.DedupKey"/> 已在途时返回 <c>false</c>。</summary>
        Task<bool> TryInsertPendingAsync(KrPlatformReceipt receipt, CancellationToken ct = default);

        /// <summary>取已到重试时间的待回执登记，按创建时间升序。</summary>
        Task<List<KrPlatformReceipt>> QueryPendingAsync(int take, CancellationToken ct = default);

        /// <summary>取指定批次的全部回执登记。</summary>
        Task<List<KrPlatformReceipt>> QueryByBatchAsync(string batchId, CancellationToken ct = default);

        /// <summary>批量更新回执状态 / 尝试次数 / 下次尝试时间；进入终态时释放去重占位。</summary>
        Task UpdateAsync(
            IReadOnlyCollection<string> ids,
            string state,
            bool incrementAttempts = false,
            DateTime? nextAttemptAt = null,
            CancellationToken ct = default);

        /// <summary>把回执失败的登记重置为待回执（人工重发），返回重置条数。</summary>
        Task<int> ResetFailedAsync(int take = 500, CancellationToken ct = default);

        /// <summary>删除一条占位登记（通用任务入队失败时回滚占位）。</summary>
        Task DeleteAsync(string id, CancellationToken ct = default);

        /// <summary>待回执 / 回执失败数量统计。</summary>
        Task<(int Pending, int Failed)> QueryCountsAsync(CancellationToken ct = default);

        /// <summary>清理已终态（Sent / Failed）的旧回执登记，返回删除条数。</summary>
        Task<int> TrimCompletedAsync(int completedRetentionDays, CancellationToken ct = default);
    }

    /// <summary>
    /// KrSetting 平台回执库实现（独立的 <see cref="KrReceiptDbContext"/>，不依赖通用任务库）。
    /// </summary>
    public sealed class KrPlatformReceiptRepository
        : RepositoryBase<KrPlatformReceipt, KrReceiptDbContext>, IKrPlatformReceiptRepository
    {
        public KrPlatformReceiptRepository(IDbContextFactory<KrReceiptDbContext> factory) : base(factory)
        {
        }

        /// <inheritdoc />
        public Task EnsureSchemaAsync(CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                await db.Database.EnsureCreatedAsync(ct);
                return 0;
            }, ct: ct);

        /// <inheritdoc />
        public Task<bool> TryInsertPendingAsync(KrPlatformReceipt receipt, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                if (!string.IsNullOrWhiteSpace(receipt.DedupKey) &&
                    await db.KrPlatformReceipts.AnyAsync(r => r.DedupKey == receipt.DedupKey, ct))
                {
                    return false;
                }

                db.KrPlatformReceipts.Add(receipt);

                try
                {
                    await db.SaveChangesAsync(ct);
                    return true;
                }
                catch (DbUpdateException) when (!string.IsNullOrWhiteSpace(receipt.DedupKey))
                {
                    // 并发下唯一索引兜底：同指纹已有记录（其它异常照常抛出）
                    if (await db.KrPlatformReceipts.AnyAsync(r => r.DedupKey == receipt.DedupKey, ct))
                    {
                        return false;
                    }

                    throw;
                }
            }, ct: ct);

        /// <inheritdoc />
        public Task<List<KrPlatformReceipt>> QueryPendingAsync(int take, CancellationToken ct = default)
        {
            if (take <= 0)
            {
                take = 500;
            }

            DateTime now = DateTime.Now;

            return WithContextAsync(async db =>
                await db.KrPlatformReceipts
                    .AsNoTracking()
                    .Where(r => r.State == KrReceiptState.Pending &&
                                (r.NextAttemptAt == null || r.NextAttemptAt <= now))
                    .OrderBy(r => r.CreatedAt)
                    .Take(take)
                    .ToListAsync(ct), ct: ct);
        }

        /// <inheritdoc />
        public Task<List<KrPlatformReceipt>> QueryByBatchAsync(string batchId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(batchId))
            {
                return Task.FromResult(new List<KrPlatformReceipt>());
            }

            return WithContextAsync(async db =>
                await db.KrPlatformReceipts
                    .AsNoTracking()
                    .Where(r => r.BatchId == batchId)
                    .OrderBy(r => r.CreatedAt)
                    .ToListAsync(ct), ct: ct);
        }

        /// <inheritdoc />
        public Task UpdateAsync(
            IReadOnlyCollection<string> ids,
            string state,
            bool incrementAttempts = false,
            DateTime? nextAttemptAt = null,
            CancellationToken ct = default)
        {
            if (ids.Count == 0)
            {
                return Task.CompletedTask;
            }

            var set = ids as ISet<string> ?? ids.ToHashSet(StringComparer.OrdinalIgnoreCase);

            return WithContextAsync(async db =>
            {
                var rows = await db.KrPlatformReceipts
                    .Where(r => set.Contains(r.Id))
                    .ToListAsync(ct);

                foreach (var row in rows)
                {
                    row.State = state;
                    row.NextAttemptAt = nextAttemptAt;
                    row.UpdatedAt = DateTime.Now;

                    if (state is KrReceiptState.Sent or KrReceiptState.Failed)
                    {
                        row.DedupKey = null;
                    }

                    if (incrementAttempts)
                    {
                        row.Attempts++;
                    }
                }

                await db.SaveChangesAsync(ct);
                return 0;
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<int> ResetFailedAsync(int take = 500, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var rows = await db.KrPlatformReceipts
                    .Where(r => r.State == KrReceiptState.Failed)
                    .OrderBy(r => r.CreatedAt)
                    .Take(Math.Max(take, 1))
                    .ToListAsync(ct);

                if (rows.Count == 0)
                {
                    return 0;
                }

                foreach (var row in rows)
                {
                    row.State = KrReceiptState.Pending;
                    row.Attempts = 0;
                    row.NextAttemptAt = null;
                    row.UpdatedAt = DateTime.Now;
                }

                await db.SaveChangesAsync(ct);
                return rows.Count;
            }, ct: ct);

        /// <inheritdoc />
        public Task DeleteAsync(string id, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var row = await db.KrPlatformReceipts.FirstOrDefaultAsync(r => r.Id == id, ct);
                if (row is not null)
                {
                    db.KrPlatformReceipts.Remove(row);
                    await db.SaveChangesAsync(ct);
                }

                return 0;
            }, ct: ct);

        /// <inheritdoc />
        public Task<(int Pending, int Failed)> QueryCountsAsync(CancellationToken ct = default)
            => WithContextAsync(async db =>
                (
                    await db.KrPlatformReceipts.CountAsync(r => r.State == KrReceiptState.Pending, ct),
                    await db.KrPlatformReceipts.CountAsync(r => r.State == KrReceiptState.Failed, ct)
                ), ct: ct);

        /// <inheritdoc />
        public Task<int> TrimCompletedAsync(int completedRetentionDays, CancellationToken ct = default)
        {
            if (completedRetentionDays <= 0)
            {
                return Task.FromResult(0);
            }

            var threshold = DateTime.Now.AddDays(-completedRetentionDays);

            return WithContextAsync(async db =>
            {
                var expired = await db.KrPlatformReceipts
                    .Where(r => (r.State == KrReceiptState.Sent || r.State == KrReceiptState.Failed) &&
                                r.UpdatedAt != null &&
                                r.UpdatedAt < threshold)
                    .Take(2000)
                    .ToListAsync(ct);

                if (expired.Count == 0)
                {
                    return 0;
                }

                db.KrPlatformReceipts.RemoveRange(expired);
                await db.SaveChangesAsync(ct);
                return expired.Count;
            }, ct: ct);
        }
    }
}
