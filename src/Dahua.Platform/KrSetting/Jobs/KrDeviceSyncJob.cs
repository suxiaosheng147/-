using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Sdk;
using DahuaMachineDocking.Sdk.DeviceOps;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DahuaMachineDocking.Platform.KrSetting.Jobs
{
    /// <summary>
    /// KrSetting：设备信息同步定时任务。
    /// 按 <c>Platform:KrSetting:Crontab:SyncDevices</c> 周期遍历在线设备，
    /// 交由统一平台编排执行一轮同步。
    /// </summary>
    public sealed class KrDeviceSyncJob : CronBackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly PlatformSyncOrchestrator _orchestrator;
        private readonly ILogger<KrDeviceSyncJob> _logger;

        public KrDeviceSyncJob(
            DeviceManager devices,
            PlatformSyncOrchestrator orchestrator,
            IConfiguration configuration,
            ILogger<KrDeviceSyncJob> logger)
            : base(configuration, logger, KrSettingCrontabKeys.SyncDevices, "KrSetting 设备信息同步")
        {
            _devices = devices;
            _orchestrator = orchestrator;
            _logger = logger;
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            var online = _devices.Snapshot();
            if (online.Count == 0)
            {
                _logger.LogDebug("当前无在线设备，跳过同步");
                return;
            }

            foreach (var device in online)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // SDK 调用前守卫：遍历过程中设备可能已经掉线
                if (!_devices.EnsureOnline(device.MachineSN, out var machine, out var reason))
                {
                    LogHelper.Info($"跳过设备同步：{reason}");
                    continue;
                }

                try
                {
                    await SyncDeviceAsync(machine, cancellationToken);
                }
                catch (Exception ex)
                {
                    LogHelper.Error($"设备{machine.MachineSN} 信息同步异常：", ex);
                }
            }
        }

        /// <summary>同步单台设备（供手动触发入口复用）。</summary>
        public async Task SyncDeviceAsync(DeviceConnection machine, CancellationToken cancellationToken = default)
        {
            if (machine == null)
                return;

            // SDK 调用前守卫
            if (!_devices.EnsureOnline(machine.MachineSN, out machine, out var offlineReason))
            {
                LogHelper.Info($"跳过设备同步：{offlineReason}");
                return;
            }

            await _orchestrator.SyncDeviceAsync(machine, cancellationToken);
        }
    }
}
