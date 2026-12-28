using DahuaMachineDocking.Repository.Contexts;
using DahuaMachineDocking.Repository.Options;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.Repository
{
    /// <summary>
    /// 仓储层依赖注入注册：三套独立数据库（任务库 / 事件库 / 鉴权库）的配置、
    /// DbContext 工厂与仓储实现统一在此装配。
    /// </summary>
    public static class RepositoryModule
    {
        /// <summary>注册全部配置、DbContext 工厂与仓储单例。</summary>
        public static IServiceCollection AddDahuaRepositories(this IServiceCollection services, IConfiguration configuration)
        {
            // 任务库配置（单例 + IOptions 指向同一份实例）
            var taskOptions = AcsTaskQueueOptions.FromConfiguration(configuration);
            services.AddSingleton(taskOptions);
            services.AddSingleton<IOptions<AcsTaskQueueOptions>>(Microsoft.Extensions.Options.Options.Create(taskOptions));

            // 事件库 / 鉴权库 / 时间基准配置
            services.Configure<AcsEventStoreOptions>(configuration.GetSection(AcsEventStoreOptions.SectionName));
            services.Configure<ApiAuthOptions>(configuration.GetSection(ApiAuthOptions.SectionName));
            services.Configure<DahuaTimeOptions>(configuration.GetSection(DahuaTimeOptions.SectionName));

            services.AddSingleton(sp => sp.GetRequiredService<IOptions<AcsEventStoreOptions>>().Value);
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<ApiAuthOptions>>().Value);

            services.AddDbContextFactory<DeviceTaskDbContext>(builder => ConfigureTaskDb(builder, taskOptions));
            services.AddDbContextFactory<AcsEventDbContext>((sp, builder) =>
                ConfigureEventDb(builder, sp.GetRequiredService<IOptions<AcsEventStoreOptions>>().Value));
            services.AddDbContextFactory<ApiAuthDbContext>((sp, builder) =>
                ConfigureAuthDb(builder, sp.GetRequiredService<IOptions<ApiAuthOptions>>().Value));

            services.AddSingleton<IDeviceTaskRepository, DeviceTaskRepository>();
            services.AddSingleton<IAcsEventRepository, AcsEventRepository>();
            services.AddSingleton<IApiClientRepository, ApiClientRepository>();

            return services;
        }

        /// <summary>KrSetting 回执库 Provider 选择（Sqlite / MySql / SqlServer）。</summary>
        public static void ConfigureKrReceiptDb(DbContextOptionsBuilder builder, KrReceiptStoreOptions options)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case AcsTaskStoreProvider.MySql:
                    builder.UseMySql(
                        RequireConnectionString(options.ConnectionString, KrReceiptStoreOptions.SectionName, "MySql"),
                        MySqlServerVersion.Parse(string.IsNullOrWhiteSpace(options.ServerVersion) ? "8.0.36" : options.ServerVersion.Trim()),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                case AcsTaskStoreProvider.SqlServer:
                    builder.UseSqlServer(
                        RequireConnectionString(options.ConnectionString, KrReceiptStoreOptions.SectionName, "SqlServer"),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                default:
                    var path = Path.GetFullPath(
                        string.IsNullOrWhiteSpace(options.DatabasePath) ? "./storage/kr-receipts.db" : options.DatabasePath.Trim(),
                        AppContext.BaseDirectory);
                    EnsureDirectory(path);
                    builder.UseSqlite($"Data Source={path}", o => o.CommandTimeout(commandTimeout));
                    break;
            }
        }

        /// <summary>任务库 Provider 选择（Sqlite / MySql / SqlServer）。</summary>
        public static void ConfigureTaskDb(DbContextOptionsBuilder builder, AcsTaskQueueOptions options)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case AcsTaskStoreProvider.MySql:
                    builder.UseMySql(
                        RequireConnectionString(options.ConnectionString, "Dahua:TaskQueue", "MySql"),
                        MySqlServerVersion.Parse(string.IsNullOrWhiteSpace(options.ServerVersion) ? "8.0.36" : options.ServerVersion.Trim()),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                case AcsTaskStoreProvider.SqlServer:
                    builder.UseSqlServer(
                        RequireConnectionString(options.ConnectionString, "Dahua:TaskQueue", "SqlServer"),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                default:
                    var path = !string.IsNullOrWhiteSpace(options.DatabasePath)
                        ? Path.GetFullPath(options.DatabasePath.Trim(), AppContext.BaseDirectory)
                        : Path.GetFullPath("./storage/dahua-tasks.db", AppContext.BaseDirectory);
                    EnsureDirectory(path);
                    builder.UseSqlite($"Data Source={path}", o => o.CommandTimeout(commandTimeout));
                    break;
            }
        }

        /// <summary>事件库 Provider 选择（Sqlite / MySql / SqlServer）。</summary>
        public static void ConfigureEventDb(DbContextOptionsBuilder builder, AcsEventStoreOptions options)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case EventStoreProvider.MySql:
                    builder.UseMySql(
                        RequireConnectionString(options.ConnectionString, "Dahua:EventStore", "MySql"),
                        MySqlServerVersion.Parse(string.IsNullOrWhiteSpace(options.ServerVersion) ? "8.0.36" : options.ServerVersion.Trim()),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                case EventStoreProvider.SqlServer:
                    builder.UseSqlServer(
                        RequireConnectionString(options.ConnectionString, "Dahua:EventStore", "SqlServer"),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                default:
                    var path = string.IsNullOrWhiteSpace(options.SqlitePath)
                        ? "./storage/dahua-events.db"
                        : options.SqlitePath.Trim();
                    path = Path.GetFullPath(path, AppContext.BaseDirectory);
                    EnsureDirectory(path);
                    builder.UseSqlite($"Data Source={path}", o => o.CommandTimeout(commandTimeout));
                    break;
            }
        }

        /// <summary>鉴权库 Provider 选择（Sqlite / MySql / SqlServer）。</summary>
        public static void ConfigureAuthDb(DbContextOptionsBuilder builder, ApiAuthOptions options)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case ApiAuthStoreProvider.MySql:
                    builder.UseMySql(
                        RequireConnectionString(options.ConnectionString, "Dahua:ApiAuth", "MySql"),
                        MySqlServerVersion.Parse(string.IsNullOrWhiteSpace(options.ServerVersion) ? "8.0.36" : options.ServerVersion.Trim()),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                case ApiAuthStoreProvider.SqlServer:
                    builder.UseSqlServer(
                        RequireConnectionString(options.ConnectionString, "Dahua:ApiAuth", "SqlServer"),
                        o => { o.CommandTimeout(commandTimeout); o.EnableRetryOnFailure(3); });
                    break;

                default:
                    var path = string.IsNullOrWhiteSpace(options.DatabasePath)
                        ? "./storage/dahua-auth.db"
                        : options.DatabasePath.Trim();
                    path = Path.GetFullPath(path, AppContext.BaseDirectory);
                    EnsureDirectory(path);
                    builder.UseSqlite($"Data Source={path}", o => o.CommandTimeout(commandTimeout));
                    break;
            }
        }

        private static string RequireConnectionString(string? connectionString, string section, string provider)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"{section}:Provider={provider} 时必须配置 {section}:ConnectionString。");
            }

            return connectionString.Trim();
        }

        private static void EnsureDirectory(string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
    }
}
