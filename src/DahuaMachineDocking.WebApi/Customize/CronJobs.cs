using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.Platform;

namespace DaHuaMachineDocking.Customize
{
    /// <summary>
    /// Customize 定时任务基类：用 CronJobScheduler + NCrontab 按周期触发，遍历所有在线设备。
    /// </summary>
    public abstract class CronBackgroundService : BackgroundService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger _logger;
        private readonly string _cronConfigKey;
        private readonly string _jobName;
        private int _running;

        protected CronBackgroundService(
            IConfiguration configuration,
            ILogger logger,
            string cronConfigKey,
            string jobName)
        {
            _configuration = configuration;
            _logger = logger;
            _cronConfigKey = cronConfigKey;
            _jobName = jobName;
        }

        protected abstract Task ExecuteOnceAsync(CancellationToken cancellationToken);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            string? cron = _configuration[_cronConfigKey];
            if (string.IsNullOrWhiteSpace(cron))
            {
                LogHelper.Error($"{_jobName} 未配置 Cron 表达式（{_cronConfigKey}），定时任务未启动");
                return;
            }

            try
            {
                using var scheduler = new CronJobScheduler();
                scheduler.AddJob(cron, async ct => await SafeExecuteAsync(ct));
                LogHelper.Info($"{_jobName} 定时任务已启动，Cron：{cron}");
                _logger.LogInformation("{Job} 定时任务已启动，Cron：{Cron}", _jobName, cron);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
            catch (Exception ex)
            {
                LogHelper.Error($"{_jobName} 定时任务异常：", ex);
            }
        }

        private async Task SafeExecuteAsync(CancellationToken cancellationToken)
        {
            // 同一任务上一轮未执行完时跳过本轮，避免叠加
            if (Interlocked.Exchange(ref _running, 1) == 1)
            {
                LogHelper.Info($"{_jobName} 上一轮尚未结束，跳过本轮");
                return;
            }

            try
            {
                await ExecuteOnceAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"{_jobName} 执行异常：", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        }
    }

    /// <summary>
    /// Customize：设备信息同步定时任务。
    /// 按 Crontab:SyncDevices 周期遍历在线设备，交由统一平台编排执行一轮同步。
    /// </summary>
    public sealed class DeviceSyncJob : CronBackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly PlatformSyncOrchestrator _orchestrator;
        private readonly ILogger<DeviceSyncJob> _logger;

        public DeviceSyncJob(
            DeviceManager devices,
            PlatformSyncOrchestrator orchestrator,
            IConfiguration configuration,
            ILogger<DeviceSyncJob> logger)
            : base(configuration, logger, "Crontab:SyncDevices", "Customize 设备信息同步")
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

        /// <summary>
        /// 同步单台设备
        /// </summary>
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
