using DahuaMachineDocking.WebApi.Services;

namespace DahuaMachineDocking.WebApi.Customize
{
    /// <summary>
    /// Customize：远程服务配置上报定时任务。
    ///
    /// <para>
    /// 按 <c>Crontab:RemoteServiceConfig</c> 触发（默认每 2 分钟），遍历所有在线设备，
    /// 逐台 <c>POST Platform:KrSetting:RemoteServiceConfigUrl</c>，
    /// 报文为 <c>{ "RemoteServiceConfigId": "", "DeviceId": "<设备 SN>" }</c>，
    /// 详见 <see cref="RemoteServiceConfigPushService"/>。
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

        /// <summary>构造函数</summary>
        /// <param name="service">上报服务</param>
        /// <param name="configuration">配置（读 <c>Crontab:RemoteServiceConfig</c>）</param>
        /// <param name="logger">日志</param>
        public RemoteServiceConfigCronJob(
            RemoteServiceConfigPushService service,
            IConfiguration configuration,
            ILogger<RemoteServiceConfigCronJob> logger)
            : base(configuration, logger, "Crontab:RemoteServiceConfig", "远程服务配置上报")
        {
            _service = service;
        }

        /// <inheritdoc />
        protected override Task ExecuteOnceAsync(CancellationToken cancellationToken)
            => _service.PushAsync(cancellationToken);
    }
}
