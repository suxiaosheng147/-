using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Platform.Jobs;
using DahuaMachineDocking.Platform.KrSetting;

namespace DahuaMachineDocking.Platform
{
    /// <summary>
    /// 统一平台对接模块：注册平台无关的同步编排与定时任务，并按 <c>Platform:Provider</c>
    /// 分派到具体平台适配器模块（如 <see cref="KrSettingPlatformModule"/>）。
    /// </summary>
    public static class DahuaPlatformModule
    {
        /// <summary>注册平台适配器、命令执行器、同步编排与平台定时任务。</summary>
        public static IServiceCollection AddDahuaPlatform(this IServiceCollection services, IConfiguration configuration)
        {
            string provider = configuration["Platform:Provider"] is { Length: > 0 } configuredProvider
                ? configuredProvider.Trim()
                : "KrSetting";

            // 平台无关的通用编排 / 执行 / 定时任务（只依赖契约，由具体平台模块补齐实现）
            services.AddSingleton<PlatformCommandApplier>();
            services.AddSingleton<PlatformSyncOrchestrator>();

            services.AddSingleton<PlatformDeviceSyncJob>();
            services.AddSingleton<IPlatformDeviceSyncJob>(sp => sp.GetRequiredService<PlatformDeviceSyncJob>());
            services.AddHostedService(sp => sp.GetRequiredService<PlatformDeviceSyncJob>());

            services.AddSingleton<RemoteServiceConfigPushService>();
            services.AddHostedService<RemoteServiceConfigCronJob>();

            // 平台适配器分派：新增平台在此加一个分支 + 对应 XxxPlatformModule
            if (string.Equals(provider, "KrSetting", StringComparison.OrdinalIgnoreCase))
            {
                services.AddKrSettingPlatform(configuration);
            }
            else
            {
                throw new InvalidOperationException($"不支持的平台适配器：{provider}（当前仅支持 KrSetting）");
            }

            return services;
        }
    }
}
