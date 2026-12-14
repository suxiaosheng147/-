namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>鉴权库使用的数据库类型。</summary>
    public enum ApiAuthStoreProvider
    {
        /// <summary>SQLite（单机默认）。</summary>
        Sqlite,

        /// <summary>MySQL / MariaDB。</summary>
        MySql,

        /// <summary>SQL Server。</summary>
        SqlServer,
    }

    /// <summary>
    /// 接口鉴权配置（配置节 <c>Dahua:ApiAuth</c>）。
    ///
    /// <para>
    /// 对接方用 <c>client_id</c> + <c>client_secret</c> 换 AccessToken，
    /// 之后所有 <c>/api/*</c> 请求都要带 token。密钥与 token 都只存哈希，不存明文。
    /// </para>
    /// </summary>
    public sealed class ApiAuthOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:ApiAuth";

        /// <summary>是否启用鉴权（关闭后所有 /api 接口匿名可访问，仅建议内网排障时临时关闭）。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>数据库类型：Sqlite / MySql / SqlServer。</summary>
        public string Provider { get; set; } = nameof(ApiAuthStoreProvider.Sqlite);

        /// <summary>连接字符串（MySql / SqlServer 必填）。</summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>MySQL 服务端版本（Pomelo 需要）。</summary>
        public string ServerVersion { get; set; } = "8.0.36";

        /// <summary>SQLite 库文件路径（相对程序目录）。</summary>
        public string DatabasePath { get; set; } = "./storage/dahua-auth.db";

        /// <summary>SQL 命令超时（秒）。</summary>
        public int CommandTimeoutSeconds { get; set; } = 30;

        /// <summary>调用方表名。</summary>
        public string TableName { get; set; } = "ApiClients";

        /// <summary>访问日志表名。</summary>
        public string AccessLogTableName { get; set; } = "ApiClientAccessLogs";

        /// <summary>是否记录访问日志（每次校验通过的请求来源 IP / 方法 / 路径）。</summary>
        public bool AccessLogEnabled { get; set; } = true;

        /// <summary>同一 client_id + IP 的日志写入间隔（秒），避免每请求一行。</summary>
        public int AccessLogIntervalSeconds { get; set; } = 30;

        /// <summary>访问日志保留天数。</summary>
        public int AccessLogRetentionDays { get; set; } = 30;

        /// <summary>过期日志清理的扫描间隔（小时）。</summary>
        public int AccessLogSweepHours { get; set; } = 1;

        /// <summary>token 默认有效期（分钟）；<c>&lt;=0</c> 表示永不过期。</summary>
        public int TokenLifetimeMinutes { get; set; } = 120;

        /// <summary>自定义 token 请求头名（同时兼容 <c>AccessToken</c>）。</summary>
        public string TokenHeaderName { get; set; } = "X-Access-Token";

        /// <summary>是否允许查询参数 <c>?accessToken=</c>（便于浏览器直接取图）。</summary>
        public bool AllowQueryToken { get; set; } = true;

        /// <summary>受保护的路径前缀；为空表示保护所有路径。</summary>
        public string[]? ProtectedPrefixes { get; set; }

        /// <summary>不保护的路径（精确或前缀匹配）。</summary>
        public string[] ExcludePaths { get; set; } = Array.Empty<string>();

        /// <summary>是否记录最后访问时间 / 累计次数（访问日志由 <see cref="AccessLogEnabled"/> 单独控制）。</summary>
        public bool RecordLastAccess { get; set; } = true;

        /// <summary>token 校验结果的内存缓存时长（秒）；<c>0</c> 表示每个请求都查库。</summary>
        public int CacheSeconds { get; set; } = 30;

        /// <summary>表为空时是否自动创建默认客户端。</summary>
        public bool SeedDefaultClient { get; set; } = true;

        /// <summary>默认客户端的 client_id。</summary>
        public string SeedClientId { get; set; } = "dahua-acs";

        /// <summary>默认客户端的 client_secret（留空则随机生成并在启动日志里打印一次）。</summary>
        public string SeedClientSecret { get; set; } = string.Empty;

        /// <summary>默认客户端的显示名。</summary>
        public string SeedClientName { get; set; } = "默认接入方（开机自动创建）";

        /// <summary>把配置里的 Provider 文本解析为枚举（无法识别时回退 SQLite）。</summary>
        public ApiAuthStoreProvider ResolveProvider()
        {
            if (Enum.TryParse<ApiAuthStoreProvider>(Provider?.Trim(), ignoreCase: true, out var parsed))
            {
                return parsed;
            }

            var text = Provider?.Trim().ToLowerInvariant() ?? string.Empty;

            if (text is "mssql" or "sqlserver" or "sql server")
            {
                return ApiAuthStoreProvider.SqlServer;
            }

            if (text is "mysql" or "mariadb")
            {
                return ApiAuthStoreProvider.MySql;
            }

            return ApiAuthStoreProvider.Sqlite;
        }

        /// <summary>受保护前缀（未配置时默认 <c>/api</c>）。</summary>
        public IReadOnlyList<string> ResolveProtectedPrefixes()
            => ProtectedPrefixes is { Length: > 0 } configured
                ? configured.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList()
                : new List<string> { "/api" };
    }
}
