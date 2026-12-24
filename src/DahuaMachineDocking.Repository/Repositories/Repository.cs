using System.Linq.Expressions;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 仓储基础契约：基于 <see cref="IDbContextFactory{TContext}"/> 的短生命周期上下文，
    /// 兼容 Singleton 业务服务；多语句操作可通过 <see cref="WithContextAsync{TResult}"/> 共享同一上下文。
    /// </summary>
    public interface IRepository<TEntity, TContext>
        where TEntity : class
        where TContext : DbContext
    {
        /// <summary>在单个上下文内执行操作；<paramref name="saveChanges"/> 为 true 时结束时统一保存。</summary>
        Task<TResult> WithContextAsync<TResult>(
            Func<TContext, Task<TResult>> action,
            bool saveChanges = false,
            CancellationToken ct = default);

        /// <summary>条件查询单条实体。</summary>
        Task<TEntity?> FindAsync(
            Expression<Func<TEntity, bool>> predicate,
            bool asNoTracking = true,
            CancellationToken ct = default);

        /// <summary>条件查询实体列表。</summary>
        Task<List<TEntity>> ListAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            bool asNoTracking = true,
            CancellationToken ct = default);

        /// <summary>新增实体。</summary>
        Task AddAsync(TEntity entity, CancellationToken ct = default);

        /// <summary>统计符合条件的条数。</summary>
        Task<long> CountAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            CancellationToken ct = default);
    }

    /// <summary>
    /// 基于 <see cref="IDbContextFactory{TContext}"/> 的仓储基类。
    /// </summary>
    public abstract class RepositoryBase<TEntity, TContext> : IRepository<TEntity, TContext>
        where TEntity : class
        where TContext : DbContext
    {
        protected readonly IDbContextFactory<TContext> Factory;

        protected RepositoryBase(IDbContextFactory<TContext> factory)
        {
            Factory = factory;
        }

        /// <inheritdoc />
        public async Task<TResult> WithContextAsync<TResult>(
            Func<TContext, Task<TResult>> action,
            bool saveChanges = false,
            CancellationToken ct = default)
        {
            await using var db = await Factory.CreateDbContextAsync(ct);
            var result = await action(db);

            if (saveChanges)
            {
                await db.SaveChangesAsync(ct);
            }

            return result;
        }

        /// <inheritdoc />
        public Task<TEntity?> FindAsync(
            Expression<Func<TEntity, bool>> predicate,
            bool asNoTracking = true,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                IQueryable<TEntity> query = db.Set<TEntity>();
                if (asNoTracking)
                {
                    query = query.AsNoTracking();
                }

                return await query.FirstOrDefaultAsync(predicate, ct);
            }, ct: ct);

        /// <inheritdoc />
        public Task<List<TEntity>> ListAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            bool asNoTracking = true,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                IQueryable<TEntity> query = db.Set<TEntity>();
                if (asNoTracking)
                {
                    query = query.AsNoTracking();
                }

                if (predicate != null)
                {
                    query = query.Where(predicate);
                }

                return await query.ToListAsync(ct);
            }, ct: ct);

        /// <inheritdoc />
        public Task AddAsync(TEntity entity, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                db.Set<TEntity>().Add(entity);
                await db.SaveChangesAsync(ct);
                return 0;
            }, ct: ct);

        /// <inheritdoc />
        public Task<long> CountAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            CancellationToken ct = default)
            => WithContextAsync(async db =>
                predicate == null
                    ? await db.Set<TEntity>().LongCountAsync(ct)
                    : await db.Set<TEntity>().LongCountAsync(predicate, ct), ct: ct);
    }
}
