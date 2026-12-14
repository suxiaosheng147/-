using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.Logging;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 日志模块：日志相关配置 + 目录清理。
    ///
    /// <para>
    /// 日志出口本身在 <c>Program.cs</c> 装配（<c>builder.Logging</c> → log4net），
    /// 这里只管：大华 SDK 原生日志参数（供 <see cref="DahuaSdkService"/> 使用）与保留期清理。
    /// </para>
    /// </summary>
    public static class DahuaLoggingModule
    {
        /// <summary>注册日志配置与目录清理后台服务。</summary>
        public static IServiceCollection AddDahuaLogging(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<DahuaLoggingOptions>(configuration.GetSection(DahuaLoggingOptions.SectionName));
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<DahuaLoggingOptions>>().Value);

            // 日志目录清理（log4net/*.log + logs/sdk/*.log，按保留天数）
            services.AddHostedService<LogDirectoryCleanupService>();

            return services;
        }
    }
}
