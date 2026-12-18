using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services.EventPipeline;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 宿主层桥接：把底座的「设备事件 / 设备状态」出口接到本项目的事件管线与任务队列。
    ///
    /// <para>
    /// 底座（<c>DahuaSdkService</c>）只依赖 <see cref="IDeviceEventSink"/> /
    /// <see cref="IDeviceStatusListener"/>，不认识事件管道与任务队列；本类是唯一把它们接起来的地方。
    /// </para>
    /// </summary>
    public sealed class DeviceEventBridge : IDeviceEventSink, IDeviceStatusListener
    {
        private readonly SnapEventIngestService _snapIngest;
        private readonly DeviceTaskQueue _tasks;
        private readonly ILogger<DeviceEventBridge> _logger;

        public DeviceEventBridge(
            SnapEventIngestService snapIngest,
            DeviceTaskQueue tasks,
            ILogger<DeviceEventBridge> logger)
        {
            _snapIngest = snapIngest;
            _tasks = tasks;
            _logger = logger;
        }

        public void OnAccessEvent(string deviceSn, SnapEventRawInfo info, byte[]? picture, DateTime eventTime)
            => _snapIngest.Ingest(deviceSn, info, picture, eventTime);

        public void OnDeviceOffline(string deviceSn)
        {
            _ = _tasks.FailUnfinishedByDeviceAsync(deviceSn, $"设备已掉线：{deviceSn}")
                .ContinueWith(t =>
                {
                    if (t.IsFaulted)
                        _logger.LogError(t.Exception, "标记设备 {DeviceSn} 未完成任务失败时异常", deviceSn);
                }, TaskScheduler.Default);
        }
    }
}
