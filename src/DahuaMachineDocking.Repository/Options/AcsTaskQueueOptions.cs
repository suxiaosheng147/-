namespace DahuaMachineDocking.Repository.Options
{
    /// <summary>
    /// 任务库使用的数据库类型。
    /// </summary>
    public enum AcsTaskStoreProvider
    {
        /// <summary>SQLite（单机默认，零部署）。</summary>
        Sqlite,

        /// <summary>MySQL / MariaDB（Pomelo provider）。</summary>
        MySql,

        /// <summary>SQL Server。</summary>
        SqlServer,
    }

    /// <summary>
    /// 异步下发任务库配置（配置节 <c>Dahua:TaskQueue</c>）。
    ///
    /// 与事件库（<c>Dahua:EventStore</c>）、鉴权库（<c>Dahua:ApiAuth</c>）各自独立选库，
    /// 三者可以分别落在不同的数据库里。
    /// </summary>
    public sealed class AcsTaskQueueOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:TaskQueue";

        /// <summary>是否启用任务库。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>数据库类型：Sqlite / MySql / SqlServer。</summary>
        public string Provider { get; set; } = nameof(AcsTaskStoreProvider.Sqlite);

        /// <summary>连接字符串（MySql / SqlServer 必填）。</summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>MySQL 服务端版本（Pomelo 需要）。</summary>
        public string ServerVersion { get; set; } = "8.0.36";

        /// <summary>
        /// SQLite 库文件路径（相对程序目录）。留空时用 <c>./storage/dahua-tasks.db</c>。
        /// </summary>
        public string DatabasePath { get; set; } = string.Empty;

        /// <summary>SQL 命令超时（秒）。</summary>
        public int CommandTimeoutSeconds { get; set; } = 30;

        /// <summary>Worker 轮询间隔（秒）。</summary>
        /// <remarks>D 批次（任务队列增强）接管，当前 Worker 仍走 Channel 即时唤醒。</remarks>
        public int PollSeconds { get; set; } = 5;

        /// <summary>设备离线时的重试间隔（秒）。</summary>
        /// <remarks>D 批次接管。</remarks>
        public int OfflineRetrySeconds { get; set; } = 15;

        /// <summary>临时性错误（网络 / SDK 超时）的最大重试次数。</summary>
        /// <remarks>D 批次接管。</remarks>
        public int MaxAttempts { get; set; } = 3;

        /// <summary>已结束任务的保留天数（<c>&lt;=0</c> 表示不按天清理）。</summary>
        /// <remarks>D 批次接管。</remarks>
        public int CompletedRetentionDays { get; set; } = 30;

        /// <summary>保留期清理的扫描间隔（小时）。</summary>
        /// <remarks>D 批次接管。</remarks>
        public int RetentionSweepHours { get; set; } = 1;

        /// <summary>任务表最多保留条数（超出后清理最旧的已结束任务）。</summary>
        public int MaxRetained { get; set; } = 5000;

        /// <summary>把配置里的 Provider 文本解析为枚举（无法识别时回退 SQLite）。</summary>
        public AcsTaskStoreProvider ResolveProvider()
        {
            if (Enum.TryParse<AcsTaskStoreProvider>(Provider?.Trim(), ignoreCase: true, out var parsed))
            {
                return parsed;
            }

            // 兼容写法："Mssql" / "SQLServer" / "Mysql" 等
            var text = Provider?.Trim().ToLowerInvariant() ?? string.Empty;

            if (text is "mssql" or "sqlserver" or "sql server")
            {
                return AcsTaskStoreProvider.SqlServer;
            }

            if (text is "mysql" or "mariadb")
            {
                return AcsTaskStoreProvider.MySql;
            }

            return AcsTaskStoreProvider.Sqlite;
        }

        /// <summary>从配置读取（<c>Dahua:TaskQueue</c> 节）。</summary>
        public static AcsTaskQueueOptions FromConfiguration(IConfiguration configuration)
            => configuration.GetSection(SectionName).Get<AcsTaskQueueOptions>() ?? new AcsTaskQueueOptions();
    }
}
