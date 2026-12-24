using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Models;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 鉴权库仓储契约：负责 ApiClient 与 ApiClientAccessLog 两表的持久化与查询。
    /// </summary>
    public interface IApiClientRepository
    {
        /// <summary>建库建表 + 连通性检查。</summary>
        Task EnsureSchemaAsync(CancellationToken ct = default);

        /// <summary>按 client_id 查询（忽略大小写）。</summary>
        Task<ApiClient?> FindByClientIdAsync(string clientId, CancellationToken ct = default);

        /// <summary>按 token 哈希查询（只读取，不跟踪）。</summary>
        Task<ApiClient?> FindByTokenHashAsync(string tokenHash, CancellationToken ct = default);

        /// <summary>表中是否已有调用方。</summary>
        Task<bool> AnyAsync(CancellationToken ct = default);

        /// <summary>列出全部调用方（按 ClientId 升序）。</summary>
        Task<IReadOnlyList<ApiClient>> ListAsync(CancellationToken ct = default);

        /// <summary>新增调用方。</summary>
        Task AddAsync(ApiClient client, CancellationToken ct = default);

        /// <summary>在单个上下文内加载并修改调用方，统一保存。</summary>
        Task<TResult> UpdateClientAsync<TResult>(
            string clientId,
            Func<ApiClient?, TResult> mutate,
            CancellationToken ct = default);

        /// <summary>删除调用方，返回是否删掉。</summary>
        Task<bool> DeleteAsync(string clientId, CancellationToken ct = default);

        /// <summary>查询访问日志明细（分页，最新在前）。</summary>
        Task<ApiClientAccessLogPageDto> QueryAccessLogsAsync(
            string? clientId,
            string? ip,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int pageIndex,
            int pageSize,
            CancellationToken ct = default);

        /// <summary>按来源 IP 汇总（一个 IP 一行）。</summary>
        Task<IReadOnlyList<ApiClientAccessIpDto>> QueryAccessIpsAsync(
            string? clientId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int limit = 200,
            CancellationToken ct = default);

        /// <summary>取每个 client 最近一次访问日志的 IP。</summary>
        Task<Dictionary<string, string?>> QueryLastAccessIpsAsync(
            List<string> clientIds,
            CancellationToken ct = default);

        /// <summary>记录访问统计与日志，并按保留期清理过期日志（单次上下文内完成）。</summary>
        Task RecordAccessAsync(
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
            CancellationToken ct = default);
    }
}
