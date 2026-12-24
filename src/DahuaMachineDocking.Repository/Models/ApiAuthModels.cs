namespace DahuaMachineDocking.Repository.Models
{
    /// <summary>访问日志明细。</summary>
    public sealed class ApiClientAccessLogDto
    {
        /// <summary>主键。</summary>
        public long Id { get; init; }

        /// <summary>客户端标识。</summary>
        public string ClientId { get; init; } = string.Empty;

        /// <summary>来源 IP。</summary>
        public string? Ip { get; init; }

        /// <summary>HTTP 方法。</summary>
        public string? Method { get; init; }

        /// <summary>请求路径。</summary>
        public string? Path { get; init; }

        /// <summary>访问时间。</summary>
        public DateTimeOffset AccessedAt { get; init; }
    }

    /// <summary>访问日志分页结果。</summary>
    public sealed class ApiClientAccessLogPageDto
    {
        /// <summary>总条数。</summary>
        public long Total { get; init; }

        /// <summary>页码（从 1 开始）。</summary>
        public int PageIndex { get; init; }

        /// <summary>每页条数。</summary>
        public int PageSize { get; init; }

        /// <summary>明细。</summary>
        public List<ApiClientAccessLogDto> Items { get; init; } = new();
    }

    /// <summary>按来源 IP 汇总。</summary>
    public sealed class ApiClientAccessIpDto
    {
        /// <summary>来源 IP。</summary>
        public string? Ip { get; init; }

        /// <summary>访问条数。</summary>
        public long Count { get; init; }

        /// <summary>首次访问时间。</summary>
        public DateTimeOffset FirstAt { get; init; }

        /// <summary>最近访问时间。</summary>
        public DateTimeOffset LastAt { get; init; }
    }
}
