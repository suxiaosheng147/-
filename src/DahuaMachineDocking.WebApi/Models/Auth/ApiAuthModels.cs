using System.Text.Json.Serialization;

namespace DahuaMachineDocking.WebApi.Models.Auth
{
    /// <summary>换取 token 的请求（兼容 camelCase / snake_case 两种字段名）。</summary>
    public sealed class ExchangeTokenRequest
    {
        /// <summary>客户端标识。</summary>
        public string? ClientId { get; set; }

        /// <summary>客户端密钥。</summary>
        public string? ClientSecret { get; set; }

        /// <summary>期望的有效期（分钟）；只能缩短，不能超过服务端配置。</summary>
        public int? ExpiresInMinutes { get; set; }

        /// <summary>snake_case 写法（client_id）。</summary>
        [JsonPropertyName("client_id")]
        public string? ClientIdSnake { get; set; }

        /// <summary>snake_case 写法（client_secret）。</summary>
        [JsonPropertyName("client_secret")]
        public string? ClientSecretSnake { get; set; }

        /// <summary>解析出的 client_id（两种写法取其一）。</summary>
        public string ResolveClientId() => (ClientId ?? ClientIdSnake ?? string.Empty).Trim();

        /// <summary>解析出的 client_secret（两种写法取其一）。</summary>
        public string ResolveClientSecret() => ClientSecret ?? ClientSecretSnake ?? string.Empty;
    }

    /// <summary>签发成功的 token。</summary>
    public sealed class ApiTokenDto
    {
        /// <summary>AccessToken 明文（只在此处返回）。</summary>
        public string AccessToken { get; init; } = string.Empty;

        /// <summary>令牌类型（固定 Bearer）。</summary>
        public string TokenType { get; init; } = "Bearer";

        /// <summary>客户端标识。</summary>
        public string ClientId { get; init; } = string.Empty;

        /// <summary>客户端显示名。</summary>
        public string? Name { get; init; }

        /// <summary>有效秒数（null = 永不过期）。</summary>
        public int? ExpiresIn { get; init; }

        /// <summary>过期时间（null = 永不过期）。</summary>
        public DateTimeOffset? ExpiresAt { get; init; }

        /// <summary>签发时间。</summary>
        public DateTimeOffset IssuedAt { get; init; }

        /// <summary>使用方式说明。</summary>
        public string Usage { get; init; } = "Authorization: Bearer <accessToken>（也可用请求头 X-Access-Token）";
    }

    /// <summary>调用方信息（不含任何秘密）。</summary>
    public sealed class ApiClientDto
    {
        /// <summary>主键。</summary>
        public int Id { get; init; }

        /// <summary>客户端标识。</summary>
        public string ClientId { get; init; } = string.Empty;

        /// <summary>显示名。</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>备注。</summary>
        public string? Remark { get; init; }

        /// <summary>是否启用。</summary>
        public bool Enabled { get; init; }

        /// <summary>是否已签发过 token。</summary>
        public bool HasAccessToken { get; init; }

        /// <summary>token 当前是否有效。</summary>
        public bool AccessTokenValid { get; init; }

        /// <summary>token 过期时间。</summary>
        public DateTimeOffset? AccessTokenExpiresAt { get; init; }

        /// <summary>最后访问时间。</summary>
        public DateTimeOffset? LastAccessAt { get; init; }

        /// <summary>累计访问次数。</summary>
        public int AccessCount { get; init; }

        /// <summary>访问日志里最近一条来源 IP。</summary>
        public string? LastAccessIp { get; init; }

        /// <summary>创建时间。</summary>
        public DateTimeOffset CreatedAt { get; init; }

        /// <summary>最后修改时间。</summary>
        public DateTimeOffset UpdatedAt { get; init; }
    }

    /// <summary>新建 / 重置密钥的返回（<see cref="ClientSecret"/> 明文只返回一次）。</summary>
    public sealed class ApiClientSecretDto
    {
        /// <summary>调用方信息。</summary>
        public ApiClientDto Client { get; init; } = new();

        /// <summary>client_secret 明文（仅本次返回，之后只能重置）。</summary>
        public string? ClientSecret { get; init; }
    }

    /// <summary>新建调用方请求。</summary>
    public sealed class CreateApiClientRequest
    {
        /// <summary>客户端标识（留空则自动生成）。</summary>
        public string? ClientId { get; set; }

        /// <summary>客户端密钥（留空则服务端随机生成）。</summary>
        public string? ClientSecret { get; set; }

        /// <summary>显示名。</summary>
        public string? Name { get; set; }

        /// <summary>备注。</summary>
        public string? Remark { get; set; }

        /// <summary>是否启用（默认 true）。</summary>
        public bool? Enabled { get; set; }
    }

    /// <summary>修改调用方请求（只改传入的字段）。</summary>
    public sealed class UpdateApiClientRequest
    {
        /// <summary>显示名。</summary>
        public string? Name { get; set; }

        /// <summary>备注。</summary>
        public string? Remark { get; set; }

        /// <summary>是否启用。</summary>
        public bool? Enabled { get; set; }

        /// <summary>新密钥（留空 = 不改）。</summary>
        public string? ClientSecret { get; set; }
    }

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
