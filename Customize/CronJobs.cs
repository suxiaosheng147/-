using DaHuaMachineDocking.Distribute;
using DaHuaMachineDocking.Model;
using DahuaMachineDocking.WebApi.Services;
using ISUPSDK.NETCore.Model;

namespace DahuaMachineDocking.Customize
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
    /// 按 Crontab:SyncDevices 周期遍历在线设备，先询问平台该设备走「认证规则」还是「普通同步」，
    /// 再分别执行人员/卡/人脸/门禁/请假的同步（对应原 RunDeviceTask 中的轮询逻辑）。
    /// </summary>
    public sealed class DeviceSyncJob : CronBackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly Settings _settings;
        private readonly ILogger<DeviceSyncJob> _logger;

        public DeviceSyncJob(
            DeviceManager devices,
            Settings settings,
            IConfiguration configuration,
            ILogger<DeviceSyncJob> logger)
            : base(configuration, logger, "Crontab:SyncDevices", "Customize 设备信息同步")
        {
            _devices = devices;
            _settings = settings;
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
        public async Task SyncDeviceAsync(im_machine machine, CancellationToken cancellationToken = default)
        {
            if (machine == null)
                return;

            // SDK 调用前守卫
            if (!_devices.EnsureOnline(machine.MachineSN, out machine, out var offlineReason))
            {
                LogHelper.Info($"跳过设备同步：{offlineReason}");
                return;
            }

            string authorizationToken = Common.SetToken(_settings.WebCheckCode1);
            var url = Common.GetUrl(_settings.IsAuthRuleBindMachine, machine.MachineSN, 1);
            string urlDB = await HttpHelper.GetWithRetryAsync(url, authorizationToken, cancellationToken: cancellationToken);

            if (string.IsNullOrWhiteSpace(urlDB))
                return;

            var updateSetting = JsonHepler.FromJson<UpdateData<bool>>(urlDB);
            if (updateSetting == null)
                return;

            if (updateSetting.Data)
            {
                // 认证规则模式
                await SyncAuthRuleInformation.SyncDevicesAsync(machine, _settings);
            }
            else
            {
                // 普通模式
                await SyncInformation.SyncDevicesAsync(machine, _settings, cancellationToken);
            }
        }
    }

    /// <summary>
    /// 考勤记录回补定时任务。
    /// 按 Crontab:Attendance 周期，取上两轮执行时间作为查询区间，逐设备查询门禁记录并推送。
    /// </summary>
    public sealed class AttendanceJob : CronBackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly Settings _settings;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AttendanceJob> _logger;

        public AttendanceJob(
            DeviceManager devices,
            Settings settings,
            IConfiguration configuration,
            ILogger<AttendanceJob> logger)
            : base(configuration, logger, "Crontab:Attendance", "考勤记录回补")
        {
            _devices = devices;
            _settings = settings;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            string cron = _configuration["Crontab:Attendance"] ?? string.Empty;

            // 取上两次执行时间作为查询区间（沿用原实现）
            var prevLastRun = CronTabHelper.GetPrevLastExecuteTime(cron);

            DateTime startTime = prevLastRun ?? DateTime.Now.AddMinutes(-15);
            DateTime endTime = DateTime.Now;

            _logger.LogInformation("考勤回补区间：{Start} ~ {End}", startTime, endTime);

            var online = _devices.Snapshot();
            foreach (var device in online)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // SDK 调用前守卫：遍历过程中设备可能已经掉线
                if (!_devices.EnsureOnline(device.MachineSN, out var machine, out var reason))
                {
                    LogHelper.Info($"跳过考勤回补：{reason}");
                    continue;
                }

                try
                {
                    var records = QueryDoorRecord.Query(
                        machine.lLoginID,
                        startTime,
                        endTime,
                        _settings.PicturePath,
                        _settings.PictureUrl);

                    if (records == null || records.Count == 0)
                        continue;

                    foreach (var record in records)
                    {
                        await PushAccessEvnet.Send(record, _settings, 1);
                    }

                    LogHelper.Info($"设备{machine.MachineSN} 考勤回补 {records.Count} 条");
                }
                catch (Exception ex)
                {
                    LogHelper.Error($"设备{machine.MachineSN} 考勤回补异常：", ex);
                }
            }
        }
    }
}
