using DahuaMachineDocking.WebApi.Data.Auth;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Services.Auth
{
    /// <summary>
    /// 鉴权库的依赖注入注册（EF Core，可切换 SQLite / MySQL / SQL Server）。
    /// 配置节：<c>Dahua:ApiAuth</c>。
    /// </summary>
    public static class ApiAuthStoreRegistration
    {
        /// <summary>注册鉴权库上下文工厂与配置单例。</summary>
        public static IServiceCollection AddDahuaApiAuthStore(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<ApiAuthOptions>(configuration.GetSection(ApiAuthOptions.SectionName));
            services.Configure<DahuaTimeOptions>(configuration.GetSection(DahuaTimeOptions.SectionName));

            // 业务服务直接消费配置对象（不是 IOptions<T>）
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<ApiAuthOptions>>().Value);

            services.AddDbContextFactory<ApiAuthDbContext>((sp, builder) =>
                Configure(builder, sp.GetRequiredService<ApiAuthOptions>()));

            return services;
        }

        /// <summary>按配置选择数据库。</summary>
        public static void Configure(DbContextOptionsBuilder builder, ApiAuthOptions options)
        {
            var commandTimeout = Math.Max(options.CommandTimeoutSeconds, 1);

            switch (options.ResolveProvider())
            {
                case ApiAuthStoreProvider.MySql:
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

                case ApiAuthStoreProvider.SqlServer:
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
                    var path = string.IsNullOrWhiteSpace(options.DatabasePath)
                        ? "./storage/dahua-auth.db"
                        : options.DatabasePath.Trim();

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

        private static string RequireConnectionString(ApiAuthOptions options, string provider)
        {
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                throw new InvalidOperationException(
                    $"Dahua:ApiAuth:Provider={provider} 时必须配置 Dahua:ApiAuth:ConnectionString。");
            }

            return options.ConnectionString.Trim();
        }
    }
}
