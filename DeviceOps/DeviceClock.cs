using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备墙钟的判定与换算（纯计算，不碰 SDK）。
    ///
    /// <para>
    /// 为什么要判口径：<c>NETClient.SetupDeviceTime</c> 写入的是设备"墙钟"，
    /// 而设备时区可能是 GMT+8（墙钟 = 本地时间），也可能是 UTC（墙钟 = UTC）。
    /// 按错口径下发会把设备时间整体调错一个时区偏移，门禁记录、请假时段跟着全错，
    /// 所以默认由 <see cref="DeviceClockMode.Auto"/> 用"设备当前时间更接近本地时间还是 UTC"来判定。
    /// </para>
    /// </summary>
    public static class DeviceClock
    {
        /// <summary>
        /// 两种口径的偏差都超过该秒数（12 小时）时，认为设备时间已严重漂移、
        /// 数值上判不出口径，按现场默认（本地时间）处理。
        /// </summary>
        private const double SeverelyDriftedSeconds = 12 * 60 * 60;

        /// <summary>
        /// 判定设备墙钟口径。配置为显式 <see cref="DeviceClockMode.Local"/> /
        /// <see cref="DeviceClockMode.Utc"/> 时直接沿用，只有 Auto 才做比较。
        /// </summary>
        /// <param name="configured">配置口径。</param>
        /// <param name="deviceClock">设备当前墙钟（<c>QueryDeviceTime</c> 的原始值）。</param>
        /// <param name="localNow">当前平台本地时间（UTC + <see cref="DeviceTime.Offset"/>）。</param>
        /// <param name="utcNow">当前 UTC 时间。</param>
        public static DeviceClockMode Resolve(
            DeviceClockMode configured, DateTime deviceClock, DateTime localNow, DateTime utcNow)
        {
            if (configured != DeviceClockMode.Auto)
            {
                return configured;
            }

            var toLocal = Math.Abs((deviceClock - localNow).TotalSeconds);
            var toUtc = Math.Abs((deviceClock - utcNow).TotalSeconds);

            if (toLocal > SeverelyDriftedSeconds && toUtc > SeverelyDriftedSeconds)
            {
                return DeviceClockMode.Local;
            }

            return toUtc < toLocal ? DeviceClockMode.Utc : DeviceClockMode.Local;
        }

        /// <summary>该口径下应当写入设备的墙钟时间。</summary>
        public static DateTime TargetClock(DeviceClockMode mode, DateTime localNow, DateTime utcNow)
            => mode == DeviceClockMode.Utc ? utcNow : localNow;

        /// <summary>设备墙钟与目标墙钟的偏差（秒；正值 = 设备时间慢于基准）。</summary>
        public static long DeviationSeconds(DateTime deviceClock, DateTime target)
            => (long)Math.Round((target - deviceClock).TotalSeconds);
    }
}
