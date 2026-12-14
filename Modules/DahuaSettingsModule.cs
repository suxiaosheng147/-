namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 业务配置模块：绑定 <c>Settings</c> 节（平台地址、设备账号、平台接口地址等）并解密 <c>WebCheckCode</c>。
    ///
    /// <para>
    /// 这是历史平台配置（原控制台项目沿用），与 <c>Dahua:*</c> 下的本服务配置分开：
    /// 本模块只负责"读进来并解密"，不做任何业务装配。
    /// </para>
    /// </summary>
    public static class DahuaSettingsModule
    {
        /// <summary>默认业务配置节名（可用 <c>Dahua:SettingsSection</c> 覆盖）。</summary>
        public const string DefaultSettingsSection = "Settings";

        /// <summary>设备连接与图片存储配置所在节（优先于 <c>Settings</c> 同名键）。</summary>
        public const string DeviceSectionName = "Dahua:Device";

        /// <summary>注册业务配置单例 <see cref="Settings"/>。</summary>
        public static IServiceCollection AddDahuaSettings(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton(BindSettings(configuration));

            return services;
        }

        /// <summary>
        /// 绑定业务配置并解密 <c>WebCheckCode</c>。
        /// 解密失败不中断启动：退化为原文并记录原因。
        /// </summary>
        private static Settings BindSettings(IConfiguration configuration)
        {
            var sectionName = configuration["Dahua:SettingsSection"];

            if (string.IsNullOrWhiteSpace(sectionName))
            {
                sectionName = DefaultSettingsSection;
            }

            var settings = configuration.GetSection(sectionName).Get<Settings>() ?? new Settings();

            // 设备连接与图片存储已迁到 Dahua:Device，Settings 节留同名键作兼容回退
            ApplyDeviceSection(configuration, settings);

            try
            {
                if (!string.IsNullOrWhiteSpace(settings.WebCheckCode))
                {
                    // 解密密钥可在配置中覆盖，默认沿用原项目
                    string key = string.IsNullOrWhiteSpace(settings.WebCheckCodeKey) ? "7ijn5tgb" : settings.WebCheckCodeKey!;
                    settings.WebCheckCode1 = Common.Decrypt(settings.WebCheckCode!, key);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("WebCheckCode 解密失败：", ex);
                settings.WebCheckCode1 = settings.WebCheckCode ?? string.Empty;
            }

            return settings;
        }

        /// <summary>
        /// 用 <c>Dahua:Device</c> 覆盖设备连接与图片存储字段。
        /// <para>逐字段覆盖：节里没写的键保持 <c>Settings</c> 的值，不会把其它字段清空</para>
        /// </summary>
        private static void ApplyDeviceSection(IConfiguration configuration, Settings settings)
        {
            var section = configuration.GetSection(DeviceSectionName);

            if (!section.Exists())
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(section[nameof(Settings.ServerAddress)]))
            {
                settings.ServerAddress = section[nameof(Settings.ServerAddress)]!.Trim();
            }

            if (!string.IsNullOrWhiteSpace(section[nameof(Settings.PicturePath)]))
            {
                settings.PicturePath = section[nameof(Settings.PicturePath)]!;
            }

            if (!string.IsNullOrWhiteSpace(section[nameof(Settings.PictureUrl)]))
            {
                settings.PictureUrl = section[nameof(Settings.PictureUrl)]!;
            }

            if (int.TryParse(section[nameof(Settings.InitPort)], out var initPort) && initPort > 0)
            {
                settings.InitPort = initPort;
            }
        }
    }
}
