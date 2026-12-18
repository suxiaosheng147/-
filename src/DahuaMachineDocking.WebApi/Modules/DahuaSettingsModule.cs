namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 业务配置模块：绑定设备运行时配置（配置节 <c>Dahua:Device</c>）。
    /// </summary>
    public static class DahuaSettingsModule
    {
        /// <summary>设备运行时配置节名。</summary>
        public const string DeviceSectionName = "Dahua:Device";

        /// <summary>注册业务配置单例 <see cref="Settings"/>。</summary>
        public static IServiceCollection AddDahuaSettings(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton(BindSettings(configuration));

            return services;
        }

        /// <summary>
        /// 绑定设备运行时配置（平台配置由各平台适配器自行绑定）
        /// </summary>
        private static Settings BindSettings(IConfiguration configuration)
            => configuration.GetSection(DeviceSectionName).Get<Settings>() ?? new Settings();
    }
}
