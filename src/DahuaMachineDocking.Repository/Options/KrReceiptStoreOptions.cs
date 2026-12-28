namespace DahuaMachineDocking.Repository.Options
{
    /// <summary>
    /// KrSetting 平台回执库配置（配置节 <c>Platform:KrSetting:ReceiptStore</c>）。
    /// 与设备任务库独立选库，默认落在 <c>./storage/kr-receipts.db</c>。
    /// </summary>
    public sealed class KrReceiptStoreOptions
    {
        public const string SectionName = "Platform:KrSetting:ReceiptStore";

        /// <summary>数据库类型：Sqlite / MySql / SqlServer。</summary>
        public string Provider { get; set; } = nameof(AcsTaskStoreProvider.Sqlite);

        /// <summary>连接字符串（MySql / SqlServer 必填）。</summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>MySQL 服务端版本（Pomelo 需要）。</summary>
        public string ServerVersion { get; set; } = "8.0.36";

        /// <summary>SQLite 库文件路径（相对程序目录）。</summary>
        public string DatabasePath { get; set; } = "./storage/kr-receipts.db";

        /// <summary>SQL 命令超时（秒）。</summary>
        public int CommandTimeoutSeconds { get; set; } = 30;

        public AcsTaskStoreProvider ResolveProvider()
        {
            if (Enum.TryParse<AcsTaskStoreProvider>(Provider?.Trim(), ignoreCase: true, out var parsed))
            {
                return parsed;
            }

            var text = Provider?.Trim().ToLowerInvariant() ?? string.Empty;
            if (text is "mssql" or "sqlserver" or "sql server")
            {
                return AcsTaskStoreProvider.SqlServer;
            }

            return text is "mysql" or "mariadb"
                ? AcsTaskStoreProvider.MySql
                : AcsTaskStoreProvider.Sqlite;
        }
    }
}
