using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 设备接入模块：SDK 生命周期 + 设备池。
    ///
    /// <para>
    /// 只做两件事：把 SDK 初始化/主动注册监听挂到宿主生命周期（<see cref="DahuaSdkHostedService"/>），
    /// 以及维护在线设备池（<see cref="DeviceManager"/>）。
    /// 设备交互门面见 <see cref="DahuaDeviceOpsModule"/>，定时任务见 <see cref="DahuaScheduleModule"/>。
    /// </para>
    /// </summary>
    public static class DahuaSdkModule
    {
        /// <summary>注册 SDK 服务与设备池。</summary>
        public static IServiceCollection AddDahuaSdk(this IServiceCollection services, IConfiguration configuration)
        {
            // 长驻服务：停机时给 SDK 留足时间逐台 Logout 再做 Cleanup（默认 5 秒往往不够）
            services.Configure<HostOptions>(options =>
            {
                options.ShutdownTimeout = TimeSpan.FromSeconds(30);
            });

            services.AddSingleton<DeviceManager>();

            // 底座只依赖下面两个出口接口；由宿主层的 DeviceEventBridge 把它们接到事件管线与任务队列。
            // 注意：bridge 依赖的 SnapEventIngestService / DeviceTaskQueue 在后续模块注册，
            // 但 DahuaSdkService 由 HostedService 在宿主启动后才解析，届时所有 singleton 均已注册。
            services.AddSingleton<DeviceEventBridge>();
            services.AddSingleton<IDeviceEventSink>(sp => sp.GetRequiredService<DeviceEventBridge>());
            services.AddSingleton<IDeviceStatusListener>(sp => sp.GetRequiredService<DeviceEventBridge>());

            services.AddSingleton<DahuaSdkService>();

            // 设备主动注册接入（SDK 初始化 + ListenServer 监听）
            services.AddHostedService<DahuaSdkHostedService>();

            return services;
        }

        /// <summary>装配完成提示（真正的 SDK 初始化在 <see cref="DahuaSdkHostedService"/> 里）。</summary>
        public static WebApplication UseDahuaSdk(this WebApplication app)
        {
            LogHelper.Info("设备接入模块已装配：SDK 初始化与主动注册监听由 DahuaSdkHostedService 启动");
            return app;
        }
    }
}
