using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;

namespace DahuaMachineDocking.Customize
{
    /// <summary>
    /// Customize：设备校时定时任务。
    ///
    /// <para>
    /// 按 <c>Crontab:DeviceTime</c> 周期触发（配置见 <c>Dahua:TimeSync</c>）：
    /// 先取一次时间基准（NTP 优先，取不到回退本机时间），再遍历在线设备逐台比对墙钟，
    /// 偏差超过 <c>Dahua:TimeSync:ToleranceSeconds</c> 才下发 <c>SetupDeviceTime</c>。
    /// </para>
    /// <para>
    /// 设备墙钟口径由 <see cref="DeviceClock.Resolve"/> 判定（默认 Auto），
    /// 避免把 GMT+8 的设备按 UTC 写入（或反之）导致时间整体偏移一个时区。
    /// 单台设备失败只记日志，不影响其它设备与后续轮次。
    /// </para>
    /// </summary>
    public sealed class DeviceTimeJob : CronBackgroundService
    {
        private readonly DeviceManager _devices;
        private readonly IDeviceOperations _operations;
        private readonly Settings _settings;
        private readonly DeviceTimeSyncOptions _options;
        private readonly DeviceClockMode _clockMode;
        private readonly ILogger<DeviceTimeJob> _logger;

        public DeviceTimeJob(
            DeviceManager devices,
            IDeviceOperations operations,
            Settings settings,
            DeviceTimeSyncOptions options,
            IConfiguration configuration,
            ILogger<DeviceTimeJob> logger)
            : base(configuration, logger, "Crontab:DeviceTime", "设备校时")
        {
            _devices = devices;
            _operations = operations;
            _settings = settings;
            _options = options;
            _clockMode = options.ResolveClockMode();
            _logger = logger;
        }

        protected override async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            var online = _devices.Snapshot();

            if (online.Count == 0)
            {
                _logger.LogDebug("设备校时：当前无在线设备，跳过本轮");
                return;
            }

            var baseline = await ResolveBaselineAsync(cancellationToken);

            if (baseline is null)
            {
                LogHelper.Warn("设备校时：本轮取不到时间基准（NTP 失败且未允许回退本机时间），跳过");
                return;
            }

            var (utcBaseline, source) = baseline.Value;

            // 基准取自本轮开始，遍历过程中用 Stopwatch 推进，避免逐台重复访问 NTP
            var watch = System.Diagnostics.Stopwatch.StartNew();

            int aligned = 0, adjusted = 0, failed = 0, skipped = 0;

            foreach (var device in online)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // SDK 调用前守卫：遍历过程中设备可能已经掉线
                if (!_devices.EnsureOnline(device.MachineSN, out var machine, out var reason))
                {
                    _logger.LogDebug("设备校时跳过：{Reason}", reason);
                    skipped++;
                    continue;
                }

                try
                {
                    var read = await _operations.GetDeviceClockAsync(machine, cancellationToken);

                    if (!read.Success || read.Data == default)
                    {
                        failed++;
                        LogHelper.Warn($"设备{machine.MachineSN} 校时失败：读取设备时间失败（{read.Message}）");
                        continue;
                    }

                    var deviceClock = read.Data;

                    var utcNow = utcBaseline.Add(watch.Elapsed);
                    var localNow = utcNow.Add(DeviceTime.Offset);

                    var mode = DeviceClock.Resolve(_clockMode, deviceClock, localNow, utcNow);
                    var target = DeviceClock.TargetClock(mode, localNow, utcNow);
                    var deviation = DeviceClock.DeviationSeconds(deviceClock, target);

                    if (Math.Abs(deviation) <= _options.ToleranceSeconds)
                    {
                        aligned++;
                        continue;
                    }

                    var write = await _operations.SetDeviceClockAsync(machine, target, cancellationToken);

                    if (write.Success)
                    {
                        adjusted++;
                        _logger.LogInformation(
                            "设备校时：{DeviceSn} 口径 {Mode}，偏差 {Deviation} 秒，已校准为 {Target}（基准 {Source}）",
                            machine.MachineSN,
                            Label(mode),
                            deviation,
                            target.ToString("yyyy-MM-dd HH:mm:ss"),
                            source);
                    }
                    else
                    {
                        failed++;
                        LogHelper.Warn($"设备{machine.MachineSN} 校时失败：{write.Message}");
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    failed++;
                    LogHelper.Error($"设备{machine.MachineSN} 校时异常：", ex);
                }
            }

            if (adjusted > 0 || failed > 0)
            {
                _logger.LogInformation(
                    "设备校时完成：在线 {Online} 台，已对齐 {Aligned}，校准 {Adjusted}，失败 {Failed}，跳过 {Skipped}（基准 {Source}）",
                    online.Count, aligned, adjusted, failed, skipped, source);
            }
            else
            {
                _logger.LogDebug("设备校时完成：{Online} 台设备时间均已对齐（基准 {Source}）", online.Count, source);
            }
        }

        /// <summary>
        /// 取本轮时间基准：NTP 优先，失败按配置回退本机时间；返回 null 表示本轮应跳过。
        /// </summary>
        private async Task<(DateTime UtcNow, string Source)?> ResolveBaselineAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ntpServer = string.IsNullOrWhiteSpace(_options.NtpServer)
                ? _settings.NtpServer
                : _options.NtpServer;

            if (string.IsNullOrWhiteSpace(ntpServer))
            {
                return (DateTime.UtcNow, "本机时间（未配置 NTP）");
            }

            try
            {
                // 既有实现返回北京时间（yyyy-MM-ddTHH:mm:ss）：按 UTC+8 反推 UTC，
                // 再由 DeviceTime.Offset 换算本地时间，保证与事件库/门禁记录的时间口径一致。
                var text = await Common.GetBeijingTimeAsync(ntpServer!.Trim());

                if (DateTime.TryParse(text, out var beijingTime))
                {
                    return (DateTime.SpecifyKind(beijingTime.AddHours(-8), DateTimeKind.Utc), $"NTP {ntpServer}");
                }

                LogHelper.Warn($"设备校时：NTP（{ntpServer}）返回的时间格式无法解析：{text}");
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"设备校时：从 NTP（{ntpServer}）取时间失败：{ex.Message}");
            }

            return _options.FallbackToLocalClock
                ? (DateTime.UtcNow, $"本机时间（NTP {ntpServer} 不可用，已回退）")
                : null;
        }

        /// <summary>口径的日志文案。</summary>
        private static string Label(DeviceClockMode mode) => mode switch
        {
            DeviceClockMode.Utc => "UTC",
            DeviceClockMode.Local => "本地时间",
            _ => "自动",
        };
    }
}
