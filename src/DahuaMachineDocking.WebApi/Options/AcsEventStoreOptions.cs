namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 门禁事件库配置（配置节 <c>Dahua:EventStore</c>）。
    ///
    /// 事件库与任务库、鉴权库各自独立选库（Sqlite / MySql / SqlServer），
    /// 互不影响，可分别部署到不同实例。
    /// </summary>
    public sealed class AcsEventStoreOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:EventStore";

        /// <summary>是否启用事件落库（关闭后事件仍可转发，但不入库、不可查历史）。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>数据库类型：Sqlite / MySql / SqlServer。</summary>
        public string Provider { get; set; } = nameof(EventStoreProvider.Sqlite);

        /// <summary>连接字符串（MySql / SqlServer 必填）。</summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>MySQL 服务端版本（Pomelo 需要）。</summary>
        public string ServerVersion { get; set; } = "8.0.36";

        /// <summary>SQLite 库文件路径（相对程序目录）。</summary>
        public string SqlitePath { get; set; } = "./storage/dahua-events.db";

        /// <summary>启动时是否自动建表（关闭时需人工执行 <c>docs/event-store-*.sql</c>）。</summary>
        public bool AutoCreate { get; set; } = true;

        /// <summary>表名。</summary>
        public string TableName { get; set; } = "AcsEvents";

        /// <summary>SQL 命令超时（秒）。</summary>
        public int CommandTimeoutSeconds { get; set; } = 30;

        /// <summary>是否保存报文原文（关闭可显著减小库体积）。</summary>
        public bool StorePayload { get; set; } = true;

        /// <summary>
        /// 事件图片对外 URL 前缀（例：<c>http://10.0.0.5:5118/api/events/pictures</c>）。
        /// 留空时回退 <c>Settings:PictureUrl</c>；都为空则查询结果里用相对路径。
        /// </summary>
        public string PictureUrlPrefix { get; set; } = string.Empty;

        /// <summary>报文原文最大字节数，超出后截断。</summary>
        public int MaxPayloadBytes { get; set; } = 256 * 1024;

        /// <summary>事件保留天数（<c>&lt;=0</c> 表示永久保留）。</summary>
        public int RetentionDays { get; set; }

        /// <summary>保留期清理的扫描间隔（小时）。</summary>
        public int RetentionSweepHours { get; set; } = 24;

        /// <summary>把配置里的 Provider 文本解析为枚举（无法识别时回退 SQLite）。</summary>
        public EventStoreProvider ResolveProvider()
        {
            if (Enum.TryParse<EventStoreProvider>(Provider?.Trim(), ignoreCase: true, out var parsed))
            {
                return parsed;
            }

            var text = Provider?.Trim().ToLowerInvariant() ?? string.Empty;

            if (text is "mssql" or "sqlserver" or "sql server")
            {
                return EventStoreProvider.SqlServer;
            }

            if (text is "mysql" or "mariadb")
            {
                return EventStoreProvider.MySql;
            }

            return EventStoreProvider.Sqlite;
        }
    }

    /// <summary>事件库使用的数据库类型。</summary>
    public enum EventStoreProvider
    {
        /// <summary>SQLite（单机默认）。</summary>
        Sqlite,

        /// <summary>MySQL / MariaDB。</summary>
        MySql,

        /// <summary>SQL Server。</summary>
        SqlServer,
    }
}
