using DahuaMachineDocking.WebApi.Services;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 定时任务模块：设备看门狗、设备校时、媒体目录清理（通用设备侧定时任务）。
    ///
    /// <para>
    /// 基于 <c>CronBackgroundService</c>（NCrontab），Cron 表达式在 <c>Crontab:*</c>；
    /// 平台侧定时任务由 <see cref="DahuaPlatformModule.AddDahuaPlatform"/> 注册。
    /// 依赖设备池（<see cref="DahuaSdkModule"/>）与设备交互门面（<see cref="DahuaDeviceOpsModule"/>）。
    /// </para>
    /// </summary>
    public static class DahuaScheduleModule
    {
        /// <summary>注册通用设备定时任务（校时任务受 <c>Dahua:TimeSync:Enabled</c> 控制）。</summary>
        public static IServiceCollection AddDahuaSchedule(this IServiceCollection services, IConfiguration configuration)
        {
            // 设备看门狗：周期主动探活，兜住"掉线回调丢失导致假在线"
            services.AddHostedService<DeviceWatchdogJob>();

            // 设备校时：NTP（或本机时间）→ 逐台设备，偏差超阈值才下发
            var timeSyncOptions = configuration.GetSection(DeviceTimeSyncOptions.SectionName).Get<DeviceTimeSyncOptions>()
                                  ?? new DeviceTimeSyncOptions();

            services.Configure<DeviceTimeSyncOptions>(configuration.GetSection(DeviceTimeSyncOptions.SectionName));
            services.AddSingleton(timeSyncOptions);

            if (timeSyncOptions.Enabled)
            {
                services.AddHostedService<DeviceTimeJob>();
            }

            // 媒体目录（抓拍图）清理：保留天数 + 容量上限，避免磁盘写满
            var mediaOptions = configuration.GetSection(MediaCleanupOptions.SectionName).Get<MediaCleanupOptions>()
                               ?? new MediaCleanupOptions();

            services.Configure<MediaCleanupOptions>(configuration.GetSection(MediaCleanupOptions.SectionName));
            services.AddSingleton(mediaOptions);
            services.AddHostedService<MediaDirectoryCleanupService>();

            return services;
        }
    }
}
