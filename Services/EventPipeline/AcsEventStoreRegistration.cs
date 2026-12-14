using DahuaMachineDocking.WebApi.Data.EventStore;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件库的依赖注入注册（EF Core，可切换 SQLite / MySQL / SQL Server）。
    /// 配置节：<c>Dahua:EventStore</c>。
    /// </summary>
    public static class AcsEventStoreRegistration
    {
        /// <summary>注册事件库上下文工厂与 <see cref="AcsEventStore"/>。</summary>
        public static IServiceCollection AddDahuaEventStore(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<AcsEventStoreOptions>(configuration.GetSection(AcsEventStoreOptions.SectionName));
            services.Configure<DahuaTimeOptions>(configuration.GetSection(DahuaTimeOptions.SectionName));

            // AcsEventStore 直接消费配置对象（不是 IOptions<T>），这里显式提供同一份实例
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<AcsEventStoreOptions>>().Value);

            services.AddDbContextFactory<AcsEventDbContext>((sp, builder) =>
                Configure(builder, sp.GetRequiredService<IOptions<AcsEventStoreOptions>>().Value));

            services.AddSingleton<AcsEventStore>();

            return services;
        }

        /// <summary>按配置选择数据库。</summary>
        public static void Configure(DbContextOptionsBuilder builder, AcsEventStoreOptions options)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case EventStoreProvider.MySql:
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

                case EventStoreProvider.SqlServer:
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
                    var path = string.IsNullOrWhiteSpace(options.SqlitePath)
                        ? "./storage/dahua-events.db"
                        : options.SqlitePath.Trim();

                    var fullPath = Path.GetFullPath(path, AppContext.BaseDirectory);
                    var directory = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    builder.UseSqlite($"Data Source={fullPath}", o => o.CommandTimeout(commandTimeout));

                    break;
                }
            }
        }

        private static string RequireConnectionString(AcsEventStoreOptions options, string provider)
        {
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                throw new InvalidOperationException(
                    $"Dahua:EventStore:Provider={provider} 时必须配置 Dahua:EventStore:ConnectionString。");
            }

            return options.ConnectionString.Trim();
        }
    }
}
