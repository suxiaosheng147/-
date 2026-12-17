using DaHuaMachineDocking.Model;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>远程服务配置上报的一轮统计。</summary>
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
    /// 上报报文：<c>{ "RemoteServiceConfigId": "", "DeviceId": "" }</c>。
    /// <para>
    /// 字段名保持 <b>PascalCase</b>（与平台该接口的其它报文一致，不要套 camelCase 策略）。
    /// </para>
    /// </summary>
    public sealed class RemoteServiceConfigPushRequest
    {
        /// <summary>平台侧本大华主机的配置 Id（<c>RemoteServiceConfig.Id</c>）。</summary>
        public string RemoteServiceConfigId { get; set; } = string.Empty;

        /// <summary>设备编号（设备 SN / 平台机器编号）。</summary>
        public string DeviceId { get; set; } = string.Empty;
    }

    /// <summary>
    /// 远程服务配置上报服务（Customize）：把「设备 → 远程主机」的绑定上报给平台。
    ///
    /// <para>
    /// 按 <c>Crontab:RemoteServiceConfig</c> 触发，遍历所有<b>在线</b>设备，
    /// 逐台 <c>POST Settings:RemoteServiceConfigUrl</c>，
    /// 报文见 <see cref="RemoteServiceConfigPushRequest"/>（<c>RemoteServiceConfigId</c> 取自
    /// <c>Settings:RemoteServiceConfigId</c>），
    /// Bearer token 与其它平台接口一致（<see cref="Common.SetToken"/> 用 <c>Settings:WebCheckCode1</c> 生成）。
    /// </para>
    ///
    /// <para>
    /// 单台失败只记日志并继续下一台，不中断整轮；下一轮 Cron 会自然补偿（所以不做重试，避免长尾拖慢整轮）。
    /// </para>
    /// </summary>
    public sealed class RemoteServiceConfigPushService
    {
        /// <summary>单台请求超时（秒）：平台不可达时不至于把整轮拖成几十分钟。</summary>
        private const int TimeoutSeconds = 15;

        /// <summary>相邻两台设备之间的间隔（毫秒），避免瞬间把平台接口压满。</summary>
        private const int IntervalMilliseconds = 200;

        /// <summary>日志里响应报文的最大截断长度。</summary>
        private const int MaxLogBodyLength = 300;

        private readonly DeviceManager _devices;
        private readonly Settings _settings;
        private readonly ILogger<RemoteServiceConfigPushService> _logger;

        /// <summary>构造函数</summary>
        /// <param name="devices">设备池</param>
        /// <param name="settings">平台业务配置（接口地址、配置 Id、WebCheckCode1）</param>
        /// <param name="logger">日志</param>
        public RemoteServiceConfigPushService(
            DeviceManager devices,
            Settings settings,
            ILogger<RemoteServiceConfigPushService> logger)
        {
            _devices = devices;
            _settings = settings;
            _logger = logger;
        }

        /// <summary>
        /// 遍历所有在线设备，逐台上报「设备 → 远程主机」绑定。
        /// </summary>
        /// <param name="cancellationToken">取消标记</param>
        public async Task<RemoteServiceConfigPushResult> PushAsync(CancellationToken cancellationToken = default)
        {
            var result = new RemoteServiceConfigPushResult();

            if (string.IsNullOrWhiteSpace(_settings.RemoteServiceConfigUrl))
            {
                LogHelper.Info("[远程服务配置上报] 未配置 Settings:RemoteServiceConfigUrl，本轮跳过");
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

            string url = _settings.RemoteServiceConfigUrl.Trim();
            string configId = _settings.RemoteServiceConfigId ?? string.Empty;
            string authorizationToken = PlatformApiClient.CreateToken(_settings.WebCheckCode1);

            LogHelper.Info(
                $"[远程服务配置上报] 开始：在线设备 {online.Count} 台，接口 {url}，配置 Id {(string.IsNullOrWhiteSpace(configId) ? "(空)" : configId)}");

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

                var payload = new RemoteServiceConfigPushRequest
                {
                    RemoteServiceConfigId = configId,
                    DeviceId = machine.MachineSN,
                };

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));

                try
                {
                    // 不重试（maxRetryAttempts: 1）：失败下一轮 Cron 自然补偿，避免长尾拖慢整轮
                    string body = await PlatformApiClient.PostAsync(
                        url,
                        payload,
                        authorizationToken,
                        maxRetryAttempts: 1,
                        cancellationToken: timeout.Token);

                    result.Succeeded++;
                    _logger.LogInformation(
                        "远程服务配置上报：设备 {DeviceSn} 成功，响应：{Body}",
                        machine.MachineSN,
                        Truncate(body));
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
                        $"[远程服务配置上报] 设备 {machine.MachineSN} 请求超时（{TimeoutSeconds} 秒），接口 {url}");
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

        /// <summary>截断过长的响应报文（日志里只留摘要）。</summary>
        private static string Truncate(string? body)
        {
            if (string.IsNullOrEmpty(body))
                return "(空)";

            return body.Length <= MaxLogBodyLength ? body : body[..MaxLogBodyLength] + "…";
        }
    }
}
