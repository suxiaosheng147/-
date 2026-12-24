using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Sdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DahuaMachineDocking.Platform.KrSetting.Jobs
{
    /// <summary>
    /// 远程服务配置上报的一轮统计。
    /// </summary>
    public sealed class RemoteServiceConfigPushResult
    {
        /// <summary>参与上报的在线设备数。</summary>
        public int DeviceCount { get; set; }

        /// <summary>上报成功的设备数。</summary>
        public int Succeeded { get; set; }

        /// <summary>上报失败的设备数（超时 / 异常）。</summary>
        public int Failed { get; set; }

        /// <summary>没有设备编号而跳过的设备数。</summary>
        public int Skipped { get; set; }
    }

    /// <summary>
    /// 远程服务配置上报服务（调度壳）：遍历在线设备，逐台委托当前平台适配器上报「设备 → 远程主机」绑定。
    ///
    /// <para>
    /// 单台失败只记日志并继续下一台，不中断整轮；下一轮 Cron 会自然补偿（不做重试，避免长尾拖慢整轮）。
    /// </para>
    /// </summary>
    public sealed class RemoteServiceConfigPushService
    {
        /// <summary>单台请求超时（秒）：平台不可达时不至于把整轮拖成几十分钟。</summary>
        private const int TimeoutSeconds = 15;

        /// <summary>相邻两台设备之间的间隔（毫秒），避免瞬间把平台接口压满。</summary>
        private const int IntervalMilliseconds = 200;

        private readonly DeviceManager _devices;
        private readonly IPlatformIntegration _platform;

        public RemoteServiceConfigPushService(
            DeviceManager devices,
            IPlatformIntegration platform)
        {
            _devices = devices;
            _platform = platform;
        }

        /// <summary>遍历所有在线设备，逐台上报「设备 → 远程主机」绑定。</summary>
        public async Task<RemoteServiceConfigPushResult> PushAsync(CancellationToken cancellationToken = default)
        {
            var result = new RemoteServiceConfigPushResult();

            if (!_platform.HasRemoteServiceConfigUrl)
            {
                LogHelper.Info("[远程服务配置上报] 未配置平台远程服务配置上报地址，本轮跳过");
                return result;
            }

            // 只上报在线设备：离线设备平台拿不到也没用，且会把整轮拖长
            var online = _devices.Snapshot()
                .Where(machine => _devices.IsOnline(machine.MachineSN))
                .ToList();

            if (online.Count == 0)
            {
                LogHelper.Info("[远程服务配置上报] 当前没有在线设备，本轮跳过");
                return result;
            }

            result.DeviceCount = online.Count;

            LogHelper.Info($"[远程服务配置上报] 开始：在线设备 {online.Count} 台");

            bool first = true;

            foreach (var machine in online)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // 相邻两次请求之间留点间隔，避免瞬间压满平台接口
                if (!first && IntervalMilliseconds > 0)
                {
                    await Task.Delay(IntervalMilliseconds, cancellationToken);
                }

                first = false;

                if (string.IsNullOrWhiteSpace(machine.MachineSN))
                {
                    result.Skipped++;
                    LogHelper.Info($"[远程服务配置上报] 发现一台在线设备没有设备编号，跳过（远端地址 {machine.Ip}:{machine.Port}）");
                    continue;
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));

                try
                {
                    await _platform.PushRemoteServiceConfigAsync(machine.MachineSN, timeout.Token);

                    result.Succeeded++;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    // 未携带停止信号的取消 = 单次请求超时
                    result.Failed++;
                    LogHelper.Info(
                        $"[远程服务配置上报] 设备 {machine.MachineSN} 请求超时（{TimeoutSeconds} 秒）");
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    LogHelper.Error($"[远程服务配置上报] 设备 {machine.MachineSN} 调用异常：", ex);
                }
            }

            LogHelper.Info(
                $"[远程服务配置上报] 完成：在线 {result.DeviceCount} 台，成功 {result.Succeeded} 台，失败 {result.Failed} 台，跳过 {result.Skipped} 台");

            return result;
        }
    }

    /// <summary>
    /// KrSetting：远程服务配置上报定时任务。
    ///
    /// <para>
    /// 按 <c>Platform:KrSetting:Crontab:RemoteServiceConfig</c> 触发（默认每 2 分钟），遍历所有在线设备，
    /// 逐台 <c>POST Platform:KrSetting:RemoteServiceConfigUrl</c>，
    /// 报文详见 <see cref="RemoteServiceConfigPushRequest"/>。
    /// </para>
    ///
    /// <para>
    /// 作用：让平台拿到"这台设备归哪台大华主机管"的绑定（<c>TBRemoteServiceConfigMachineSn</c>），
    /// 否则平台的人员 / 卡 / 人脸 / 门禁等设备级接口无法用设备 SN 反查主机。
    /// </para>
    /// </summary>
    public sealed class RemoteServiceConfigCronJob : CronBackgroundService
    {
        private readonly RemoteServiceConfigPushService _service;

        public RemoteServiceConfigCronJob(
            RemoteServiceConfigPushService service,
            IConfiguration configuration,
            ILogger<RemoteServiceConfigCronJob> logger)
            : base(configuration, logger, KrSettingCrontabKeys.RemoteServiceConfig, "远程服务配置上报")
        {
            _service = service;
        }

        protected override Task ExecuteOnceAsync(CancellationToken cancellationToken)
            => _service.PushAsync(cancellationToken);
    }
}
