using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Sdk;
using DahuaMachineDocking.Sdk.DeviceOps;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DahuaMachineDocking.Platform.Jobs
{
    /// <summary>
    /// 设备信息同步定时任务（平台无关）。
    /// 按 <c>Platform:{Provider}:Crontab:SyncDevices</c> 周期遍历在线设备，
    /// 交由统一平台编排执行一轮同步。
    /// </summary>
    public sealed class PlatformDeviceSyncJob : CronBackgroundService, IPlatformDeviceSyncJob
    {
        private readonly DeviceManager _devices;
        private readonly PlatformSyncOrchestrator _orchestrator;

        public PlatformDeviceSyncJob(
            DeviceManager devices,
            PlatformSyncOrchestrator orchestrator,
            IPlatformIntegration platform,
            IConfiguration configuration,
            ILogger<PlatformDeviceSyncJob> logger)
            : base(
                configuration,
                logger,
                PlatformCronKeys.For(platform.ProviderId, PlatformCronKeys.SyncDevices),
                $"{platform.ProviderId} 设备信息同步")
        {
            _devices = devices;
            _orchestrator = orchestrator;
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            var online = _devices.Snapshot();
            if (online.Count == 0)
            {
                LogHelper.Info("当前无在线设备，跳过同步");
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

        /// <inheritdoc />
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
