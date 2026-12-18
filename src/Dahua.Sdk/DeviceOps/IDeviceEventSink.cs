namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备门禁事件出口：SDK 回调线程完成投影（<see cref="SnapEventRawInfo"/> + 抓拍图）后，
    /// 通过这个接口把事件交给宿主层的事件管道。
    ///
    /// <para>
    /// 底座只认识"设备事件"本身，不认识事件管道 / 队列 / 下游转发——实现由宿主提供
    /// （<c>DeviceEventBridge</c>），底座不反向依赖任何业务服务。
    /// </para>
    /// </summary>
    public interface IDeviceEventSink
    {
        /// <summary>收到一条设备门禁事件。</summary>
        void OnAccessEvent(string deviceSn, SnapEventRawInfo info, byte[]? picture, DateTime eventTime);
    }

    /// <summary>
    /// 设备状态变化出口：底座在设备离线时通过它通知宿主，宿主负责把该设备未完成的任务标记失败。
    /// </summary>
    public interface IDeviceStatusListener
    {
        /// <summary>设备掉线。</summary>
        void OnDeviceOffline(string deviceSn);
    }
}
