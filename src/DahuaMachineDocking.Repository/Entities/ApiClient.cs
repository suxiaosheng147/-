namespace DahuaMachineDocking.Repository.Entities
{
    /// <summary>
    /// 接口调用方（表 <c>ApiClients</c> 的一行）：一个 <c>client_id</c> 对应一条记录，
    /// 同时持有 <c>client_secret</c> 的哈希与当前有效 AccessToken 的哈希。
    ///
    /// <para>
    /// 两个秘密都不存明文：<see cref="ClientSecretHash"/> 是 PBKDF2-SHA256（带随机盐），
    /// <see cref="AccessTokenHash"/> 是 token 的 SHA-256（token 本身是 32 字节随机数）。
    /// </para>
    /// </summary>
    public sealed class ApiClient
    {
        /// <summary>自增主键。</summary>
        public int Id { get; set; }

        /// <summary>客户端标识（唯一，忽略大小写比对）。</summary>
        public string ClientId { get; set; } = string.Empty;

        /// <summary>client_secret 的 PBKDF2 哈希（<c>pbkdf2-sha256$迭代次数$盐$哈希</c>）。</summary>
        public string ClientSecretHash { get; set; } = string.Empty;

        /// <summary>当前有效 AccessToken 的 SHA-256；<c>null</c> = 未签发 / 已吊销。</summary>
        public string? AccessTokenHash { get; set; }

        /// <summary>token 签发时间。</summary>
        public DateTimeOffset? AccessTokenIssuedAt { get; set; }

        /// <summary>token 过期时间；<c>null</c> = 永不过期。</summary>
        public DateTimeOffset? AccessTokenExpiresAt { get; set; }

        /// <summary>显示名称。</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>备注。</summary>
        public string? Remark { get; set; }

        /// <summary>是否启用：停用后既不能换 token，已签发的 token 也立即失效。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>创建时间。</summary>
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>最后修改时间。</summary>
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>最后一次校验通过的时间。</summary>
        public DateTimeOffset? LastAccessAt { get; set; }

        /// <summary>累计校验通过次数。</summary>
        public int AccessCount { get; set; }

        /// <summary>是否已签发过 token（不计是否过期）。</summary>
        public bool HasToken => !string.IsNullOrEmpty(AccessTokenHash);

        /// <summary>token 是否已过期。</summary>
        public bool IsTokenExpired(DateTimeOffset now) => AccessTokenExpiresAt is { } expires && expires <= now;

        /// <summary>token 当前是否可用（不含 <see cref="Enabled"/> 判断）。</summary>
        public bool IsTokenValid(DateTimeOffset now) => HasToken && !IsTokenExpired(now);
    }

    /// <summary>
    /// 调用方访问日志（表 <c>ApiClientAccessLogs</c>）：记录每次校验通过的请求来源，
    /// 用于查"同一个 token 被哪些 IP 用过"。
    /// </summary>
    public sealed class ApiClientAccessLog
    {
        /// <summary>自增主键。</summary>
        public long Id { get; set; }

        /// <summary>调用方主键。</summary>
        public int ApiClientId { get; set; }

        /// <summary>客户端标识（冗余，便于不 join 直接查）。</summary>
        public string ClientId { get; set; } = string.Empty;

        /// <summary>来源 IP。</summary>
        public string? Ip { get; set; }

        /// <summary>HTTP 方法。</summary>
        public string? Method { get; set; }

        /// <summary>请求路径（不含查询串）。</summary>
        public string? Path { get; set; }

        /// <summary>访问时间。</summary>
        public DateTimeOffset AccessedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
