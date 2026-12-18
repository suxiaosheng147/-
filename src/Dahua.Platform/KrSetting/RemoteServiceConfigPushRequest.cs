namespace DahuaMachineDocking.WebApi.Services.Platform
{
    /// <summary>「设备 → 远程主机」绑定推送请求体（KR 平台协议 DTO）。</summary>
    public sealed class RemoteServiceConfigPushRequest
    {
        /// <summary>平台侧本大华主机的配置 Id。</summary>
        public string RemoteServiceConfigId { get; set; } = string.Empty;

        /// <summary>设备编号（设备 SN / 平台机器编号）。</summary>
        public string DeviceId { get; set; } = string.Empty;
    }
}
