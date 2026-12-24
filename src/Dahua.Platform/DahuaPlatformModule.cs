using DahuaMachineDocking.Platform;
using DahuaMachineDocking.Platform.KrSetting;
using DahuaMachineDocking.Platform.KrSetting.Jobs;
using DahuaMachineDocking.Sdk;

namespace DahuaMachineDocking.Platform
{
    /// <summary>
    /// 统一平台对接模块：按 <c>Platform:Provider</c> 注册平台适配器、通用同步编排与平台定时任务。
    /// </summary>
    public static class DahuaPlatformModule
    {
        /// <summary>注册平台适配器、命令执行器、同步编排、队列抽象与 KrSetting 定时任务。</summary>
        public static IServiceCollection AddDahuaPlatform(this IServiceCollection services, IConfiguration configuration)
        {
            var krOptions = KrSettingOptions.Bind(configuration);

            string provider = configuration["Platform:Provider"] is { Length: > 0 } configuredProvider
                ? configuredProvider.Trim()
                : "KrSetting";

            if (!string.Equals(provider, "KrSetting", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"不支持的平台适配器：{provider}（当前仅支持 KrSetting）");
            }

            services.AddSingleton(krOptions);
            services.AddSingleton(sp =>
                sp.GetRequiredService<IConfiguration>()
                    .GetSection(KrSettingQueueModeOptions.FullSectionName)
                    .Get<KrSettingQueueModeOptions>() ?? new KrSettingQueueModeOptions());
            services.AddSingleton<KrPlatformApiClient>();
            services.AddSingleton<IPlatformIntegration, KrSettingPlatformIntegration>();
            services.AddSingleton<PlatformCommandApplier>();
            services.AddSingleton<IPlatformSyncQueue, PlatformSyncQueue>();
            services.AddSingleton<PlatformSyncOrchestrator>();

            // KrSetting 定时任务（Cron 表达式在 Platform:KrSetting:Crontab）
            services.AddSingleton<KrDeviceSyncJob>();
            services.AddHostedService(sp => sp.GetRequiredService<KrDeviceSyncJob>());

            if (configuration.GetValue<bool>(KrSettingQueueModeOptions.FullSectionName + ":Enabled", false))
            {
                services.AddHostedService<KrPlatformReceiptJob>();
            }

            services.AddSingleton<RemoteServiceConfigPushService>();
            services.AddHostedService<RemoteServiceConfigCronJob>();

            return services;
        }
    }
}
