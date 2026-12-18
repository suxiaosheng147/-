using DahuaMachineDocking.WebApi.Data;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Services.Tasks
{
    /// <summary>
    /// 异步下发任务库的依赖注入注册（EF Core，可切换 SQLite / MySQL / SQL Server）。
    ///
    /// <para>
    /// 配置节：<c>Dahua:TaskQueue</c>（<c>Provider</c> / <c>ConnectionString</c> / <c>DatabasePath</c>）。
    /// 旧配置 <c>TaskStorage:*</c> 仍然可读（见 <see cref="AcsTaskQueueOptions.FromConfiguration"/>），
    /// 升级现网时不需要改配置。
    /// </para>
    /// <para>
    /// 任务库、事件库（<c>Dahua:EventStore</c>）、鉴权库（<c>Dahua:ApiAuth</c>）是三套独立的数据库配置，
    /// 可以各自选择数据库类型；这里只负责任务库。
    /// </para>
    /// </summary>
    public static class DeviceTaskStoreRegistration
    {
        /// <summary>全新部署时 SQLite 库的默认相对路径。</summary>
        public const string DefaultSqlitePath = "./storage/dahua-tasks.db";

        /// <summary>历史部署（旧 <c>TaskStorage</c> 配置）下 SQLite 库的位置：程序目录。</summary>
        public const string LegacySqliteFileName = "dahua-tasks.db";

        /// <summary>注册任务库上下文工厂与配置单例。</summary>
        public static IServiceCollection AddDahuaTaskStore(this IServiceCollection services, IConfiguration configuration)
        {
            var options = AcsTaskQueueOptions.FromConfiguration(configuration);

            // 单例 + IOptions 都指向同一份实例，避免"两处读到不同值"。
            services.AddSingleton(options);
            services.AddSingleton<IOptions<AcsTaskQueueOptions>>(
                Microsoft.Extensions.Options.Options.Create(options));

            services.AddDbContextFactory<DeviceTaskDbContext>(
                builder => Configure(builder, options, configuration));

            return services;
        }

        /// <summary>
        /// 按 <see cref="AcsTaskQueueOptions.ResolveProvider"/> 选择数据库。
        /// </summary>
        public static void Configure(
            DbContextOptionsBuilder builder,
            AcsTaskQueueOptions options,
            IConfiguration configuration)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case AcsTaskStoreProvider.MySql:
                {
                    var connectionString = RequireConnectionString(options, "MySql");
                    var serverVersion = MySqlServerVersion.Parse(
                        string.IsNullOrWhiteSpace(options.ServerVersion) ? "8.0.36" : options.ServerVersion.Trim());

                    builder.UseMySql(connectionString, serverVersion, o =>
                    {
                        o.CommandTimeout(commandTimeout);
                        o.EnableRetryOnFailure(3);
                    });

                    break;
                }

                case AcsTaskStoreProvider.SqlServer:
                {
                    var connectionString = RequireConnectionString(options, "SqlServer");

                    builder.UseSqlServer(connectionString, o =>
                    {
                        o.CommandTimeout(commandTimeout);
                        o.EnableRetryOnFailure(3);
                    });

                    break;
                }

                default:
                {
                    var fullPath = ResolveSqlitePath(options);

                    builder.UseSqlite($"Data Source={fullPath}", o => o.CommandTimeout(commandTimeout));

                    break;
                }
            }
        }

        /// <summary>
        /// 解析 SQLite 库文件路径（绝对路径），并确保所在目录存在。
        ///
        /// <para>
        /// 规则（按优先级）：
        /// <list type="number">
        /// <item>显式配置了 <c>DatabasePath</c> → 用它（相对程序目录解析）；</item>
        /// <item>新路径 <c>./storage/dahua-tasks.db</c> 不存在、但程序目录下存在老的 <c>dahua-tasks.db</c>
        ///       → <b>沿用老库</b>（升级后任务历史不会"消失"）；</item>
        /// <item>其余 → 新路径 <c>./storage/dahua-tasks.db</c>。</item>
        /// </list>
        /// </para>
        /// </summary>
        public static string ResolveSqlitePath(AcsTaskQueueOptions options)
        {
            string chosen;

            if (!string.IsNullOrWhiteSpace(options.DatabasePath))
            {
                chosen = Path.GetFullPath(options.DatabasePath.Trim(), AppContext.BaseDirectory);
            }
            else
            {
                var newPath = Path.GetFullPath(DefaultSqlitePath, AppContext.BaseDirectory);
                var legacyPath = Path.Combine(AppContext.BaseDirectory, LegacySqliteFileName);

                chosen = !File.Exists(newPath) && File.Exists(legacyPath) ? legacyPath : newPath;
            }

            var directory = Path.GetDirectoryName(chosen);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            return chosen;
        }

        private static string RequireConnectionString(AcsTaskQueueOptions options, string provider)
        {
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                throw new InvalidOperationException(
                    $"Dahua:TaskQueue:Provider={provider} 时必须配置 Dahua:TaskQueue:ConnectionString。");
            }

            return options.ConnectionString.Trim();
        }
    }
}
