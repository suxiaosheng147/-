using DahuaMachineDocking.WebApi.Services.Platform;
using DahuaMachineDocking.WebApi.Services.Platform.KrSetting;
using ISUPSDK.NETCore.Model;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 统一平台对接模块：按 <c>Platform:Provider</c> 注册平台适配器与通用同步编排
    /// </summary>
    public static class DahuaPlatformModule
    {
        /// <summary>注册平台适配器、命令执行器、同步编排与队列抽象</summary>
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
            services.AddSingleton<KrPlatformApiClient>();
            services.AddSingleton<IPlatformIntegration, KrSettingPlatformIntegration>();
            services.AddSingleton<PlatformCommandApplier>();
            services.AddSingleton<IPlatformSyncQueue, PlatformSyncQueue>();
            services.AddSingleton<PlatformSyncOrchestrator>();

            return services;
        }
    }
}
