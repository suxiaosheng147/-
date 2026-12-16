using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 设备交互模块：会话（按设备串行 + 超时 + 降级）、业务门面、运行统计、能力标注。
    ///
    /// <para>
    /// 依赖 <see cref="DahuaSdkModule"/> 注册的设备池（<see cref="DeviceManager"/>）：
    /// 会话的登录句柄每次从设备池实时读取，不缓存失效句柄。
    /// </para>
    /// </summary>
    public static class DahuaDeviceOpsModule
    {
        /// <summary>注册设备交互门面与其依赖。</summary>
        public static IServiceCollection AddDahuaDeviceOps(this IServiceCollection services, IConfiguration configuration)
        {
            var timeOptions = configuration.GetSection(DahuaTimeOptions.SectionName).Get<DahuaTimeOptions>()
                              ?? new DahuaTimeOptions();

            var deviceOpsOptions = configuration.GetSection(DeviceOpsOptions.SectionName).Get<DeviceOpsOptions>()
                                   ?? new DeviceOpsOptions();

            services.Configure<DeviceOpsOptions>(configuration.GetSection(DeviceOpsOptions.SectionName));
            services.AddSingleton(deviceOpsOptions);

            // 静态配置项（只初始化一次）：时区偏移、慢调用阈值、错误映射
            DeviceTime.Configure(timeOptions.ResolveOffset());
            DaHuaMachineDocking.Distribute.SdkGuard.Configure(deviceOpsOptions);
            SdkErrorCatalog.Configure(deviceOpsOptions);

            LogHelper.Info($"设备交互层已配置：时间偏移 {DeviceTime.Offset}，慢调用阈值 {deviceOpsOptions.SlowCallThresholdMs}ms，" +
                           $"降级阈值 {deviceOpsOptions.DegradedAfterFailures} 次");

            services.AddSingleton<DeviceOpsStats>();
            services.AddSingleton<DeviceCapabilities>();
            services.AddSingleton(sp => new DeviceSessionRegistry(
                deviceSn => sp.GetRequiredService<DeviceManager>().TryGet(deviceSn, out var machine)
                    ? machine.lLoginID
                    : IntPtr.Zero,
                deviceSn => sp.GetRequiredService<DeviceManager>().GetDeviceToken(deviceSn),
                sp.GetRequiredService<DeviceOpsStats>(),
                sp.GetRequiredService<DeviceOpsOptions>()));
            services.AddSingleton<IDeviceOperations, DeviceOperations>();

            return services;
        }
    }
}
