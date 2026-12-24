using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Models;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 门禁事件库仓储契约：仅负责幂等写入、条件查询、聚合与建表补列。
    /// </summary>
    public interface IAcsEventRepository
    {
        /// <summary>建表 + 老库补列（幂等），以及连通性检查。</summary>
        Task EnsureSchemaAsync(CancellationToken ct = default);

        /// <summary>分批查询已存在的去重哈希（SQLite 参数上限保护）。</summary>
        Task<HashSet<string>> GetExistingDedupHashesAsync(
            IReadOnlyCollection<string> hashes,
            CancellationToken ct = default);

        /// <summary>批量写入事件记录。</summary>
        Task InsertBatchAsync(IReadOnlyList<AcsEventRecord> records, CancellationToken ct = default);

        /// <summary>按条件分页查询（返回当前页与总数）。</summary>
        Task<(IReadOnlyList<AcsEventRecord> Items, long Total)> QueryAsync(
            AcsEventQuery query,
            CancellationToken ct = default);

        /// <summary>按主键查询单条事件。</summary>
        Task<AcsEventRecord?> GetByIdAsync(long id, CancellationToken ct = default);

        /// <summary>维度分布（设备 / 来源 / 通道 / 开门方式 / 进出 / 失败操作码）。</summary>
        Task<AcsEventFacets> GetFacetsAsync(int limit = 50, CancellationToken ct = default);

        /// <summary>事件总行数。</summary>
        Task<long> CountAsync(CancellationToken ct = default);

        /// <summary>删除早于阈值的记录，返回删除条数。</summary>
        Task<int> DeleteOlderThanAsync(DateTimeOffset threshold, CancellationToken ct = default);
    }
}
