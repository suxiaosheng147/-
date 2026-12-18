using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 定时任务模块：设备信息同步、考勤记录回补、设备看门狗、设备校时、媒体目录清理。
    ///
    /// <para>
    /// 前四个基于 <c>Customize/CronBackgroundService</c>（NCrontab），Cron 表达式在 <c>Crontab:*</c>。
    /// 依赖设备池（<see cref="DahuaSdkModule"/>）与设备交互门面（<see cref="DahuaDeviceOpsModule"/>）。
    /// </para>
    /// </summary>
    public static class DahuaScheduleModule
    {
        /// <summary>注册定时任务（校时任务受 <c>Dahua:TimeSync:Enabled</c> 控制）。</summary>
        public static IServiceCollection AddDahuaSchedule(this IServiceCollection services, IConfiguration configuration)
        {
            // 设备信息同步（人员/卡/人脸/门禁/请假）
            // 注意：AddHostedService<T>() 只注册 IHostedService，不会注册 T 本身；
            // 这里先按具体类型注册单例，DevicesController 才能注入它手动触发同步。
            services.AddSingleton<DeviceSyncJob>();
            services.AddHostedService(sp => sp.GetRequiredService<DeviceSyncJob>());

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

            // 队列模式：平台回执（QueueMode:Enabled=true 时，整批任务结束后统一回传平台）
            if (configuration.GetValue($"{QueueModeOptions.SectionName}:Enabled", false))
            {
                services.AddHostedService<PlatformReceiptJob>();
            }

            // 远程服务配置上报：把「设备 → 平台远程主机」的绑定自动上报给平台
            // （平台落 TBRemoteServiceConfigMachineSn；没有这条绑定，设备级接口一律"未绑定远程主机"）。
            // 接口地址与主机 Id 走平台适配器配置节（Platform:KrSetting:RemoteServiceConfigUrl / RemoteServiceConfigId），
            // 与平台其它接口地址同源管理；Cron 未配置时基类会记一条警告并不启动。
            services.AddSingleton<RemoteServiceConfigPushService>();
            services.AddHostedService<RemoteServiceConfigCronJob>();

            return services;
        }
    }
}
