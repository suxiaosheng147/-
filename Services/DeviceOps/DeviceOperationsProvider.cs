using DahuaMachineDocking.WebApi.DeviceOps;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 静态服务定位器：让 <c>Customize</c> 下的静态类（<c>SyncInformation</c> / <c>SyncAuthRuleInformation</c>）
    /// 能访问 <see cref="IDeviceOperations"/> 门面，不再直接调 <c>Distribute</c> 静态方法。
    ///
    /// <para>
    /// 与 <c>PlatformSyncQueueProvider</c> 同样的模式：启动时注入实例，运行期静态访问。
    /// 未初始化时 <see cref="Current"/> 抛异常，杜绝静默回退到旧调用路径。
    /// </para>
    /// </summary>
    public static class DeviceOperationsProvider
    {
        private static IDeviceOperations? _current;

        /// <summary>启动时注入实例（幂等）。</summary>
        public static void Initialize(IDeviceOperations operations) => _current = operations;

        /// <summary>当前实例（未初始化时抛异常）。</summary>
        public static IDeviceOperations Current =>
            _current ?? throw new InvalidOperationException(
                "DeviceOperationsProvider 未初始化，请在应用启动时调用 Initialize。");
    }
}
