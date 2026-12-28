using DahuaMachineDocking.Sdk.DeviceOps;

namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>手动触发单台设备平台同步的入口（供控制器等宿主代码调用）。</summary>
    public interface IPlatformDeviceSyncJob
    {
        /// <summary>同步单台设备。</summary>
        Task SyncDeviceAsync(DeviceConnection machine, CancellationToken cancellationToken = default);
    }
}
