using System.Collections.Concurrent;
using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services;
using NetSDKCS;

namespace DahuaMachineDocking.Customize
{
    /// <summary>
    /// 设备看门狗：周期主动探活。
    ///
    /// 为什么需要它：在线判据是 lLoginID 是否有效，而 lLoginID 归零只发生在 SDK 的掉线回调里。
    /// 如果回调没来（设备断电但 TCP 未断、网络半死、SDK 内部异常），设备会"假在线"，
    /// 后续所有守卫都会放行，实际调 SDK 却一直超时。这里主动探测兜底：
    /// 连续失败达到阈值就主动注销并移出设备池，之后的守卫自然会拦住。
    /// </summary>
    public sealed class DeviceWatchdogJob : CronBackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly DahuaSdkService _sdkService;
        private readonly DeviceSessionRegistry _sessions;
        private readonly ConcurrentDictionary<string, int> _failures = new(StringComparer.OrdinalIgnoreCase);
        private readonly int _maxFailures;

        public DeviceWatchdogJob(
            DeviceManager devices,
            DahuaSdkService sdkService,
            DeviceSessionRegistry sessions,
            IConfiguration configuration,
            ILogger<DeviceWatchdogJob> logger)
            : base(configuration, logger, "Crontab:DeviceWatchdog", "设备看门狗（主动探活）")
        {
            _devices = devices;
            _sdkService = sdkService;
            _sessions = sessions;
            _maxFailures = configuration.GetValue("DeviceWatchdog:MaxFailures", 3);
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            foreach (var device in _devices.Snapshot())
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                if (!_devices.EnsureOnline(device.MachineSN, out var machine, out _))
                {
                    // 已经不在池里/句柄已失效，计数清零即可
                    _failures.TryRemove(device.MachineSN, out _);
                    continue;
                }

                bool alive = await Task.Run(() => ProbeAlive(machine.lLoginID), cancellationToken);

                if (alive)
                {
                    _failures.TryRemove(machine.MachineSN, out _);
                    // 探活成功：会话恢复健康，后续调用不再快速失败
                    _sessions.Get(machine.MachineSN).MarkHealthy();
                    continue;
                }

                int failureCount = _failures.AddOrUpdate(machine.MachineSN, 1, (_, current) => current + 1);
                _sessions.Get(machine.MachineSN).MarkDegraded();
                // 单次探活失败只告警；连续失败达到阈值才升级为错误（下面那行）
                LogHelper.Warn($"设备{machine.MachineSN} 探活失败（第 {failureCount}/{_maxFailures} 次）");

                if (failureCount >= _maxFailures)
                {
                    _failures.TryRemove(machine.MachineSN, out _);
                    LogHelper.Error($"设备{machine.MachineSN} 连续 {failureCount} 次探活失败，判定为假在线，主动注销并移出设备池");

                    // 注销会 Logout + 移出设备池 + 批量失败该设备未完成的任务
                    _sdkService.RemoveDevice(machine.MachineSN);
                    _sessions.Remove(machine.MachineSN);
                }
            }
        }

        /// <summary>
        /// 主动探活：查询设备时间，是开销最小的 SDK 调用之一。
        /// </summary>
        private static bool ProbeAlive(IntPtr loginID)
        {
            if (loginID == IntPtr.Zero)
                return false;

            try
            {
                NET_TIME deviceTime = default;
                return NETClient.QueryDeviceTime(loginID, ref deviceTime, 5000);
            }
            catch (Exception ex)
            {
                LogHelper.Error("设备探活异常：", ex);
                return false;
            }
        }
    }
}
