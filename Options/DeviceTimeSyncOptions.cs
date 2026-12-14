namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 设备校时配置（配置节 <c>Dahua:TimeSync</c>）。
    ///
    /// <para>
    /// 由 <c>Customize/DeviceTimeJob</c> 按 <c>Crontab:DeviceTime</c> 周期执行：
    /// 先取一次时间基准（NTP 优先，取不到用本机时间），再逐台比对设备墙钟，
    /// 偏差超过 <see cref="ToleranceSeconds"/> 才下发，避免每轮都写设备时间。
    /// </para>
    /// <para>
    /// <b>设备时间口径</b>：大华设备的系统时间是"墙钟"，既可能配成本地时间（GMT+8），
    /// 也可能配成 UTC（现场确有此情况）。写错口径会把设备时间整体调错一个时区偏移，
    /// 进而让门禁记录时间错乱，因此默认 <see cref="DeviceClockMode.Auto"/>：
    /// 按设备当前时间与"本机本地时间 / UTC"哪个更接近来判定口径，再按同口径下发。
    /// </para>
    /// </summary>
    public sealed class DeviceTimeSyncOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:TimeSync";

        /// <summary>是否注册校时任务（关闭后不再自动下发设备时间）。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>允许的最大偏差（秒）：设备墙钟与基准时间相差不超过该值就不下发。</summary>
        public int ToleranceSeconds { get; set; } = 30;

        /// <summary>设备时间口径文本：Auto / Local / Utc（见 <see cref="Options.DeviceClockMode"/>）。</summary>
        public string ClockMode { get; set; } = nameof(Options.DeviceClockMode.Auto);

        /// <summary>
        /// NTP 服务器（例：<c>ntp.aliyun.com</c>）。留空时回退 <c>Settings:NtpServer</c>；
        /// 都为空则直接用本机时间作为基准。
        /// </summary>
        public string? NtpServer { get; set; }

        /// <summary>NTP 取时间失败时是否回退本机时间（关闭则本轮跳过，不下发）。</summary>
        public bool FallbackToLocalClock { get; set; } = true;

        /// <summary>把配置里的口径文本解析为枚举（无法识别时回退 Auto）。</summary>
        public DeviceClockMode ResolveClockMode()
            => Enum.TryParse<DeviceClockMode>(ClockMode?.Trim(), ignoreCase: true, out var parsed)
                ? parsed
                : Options.DeviceClockMode.Auto;
    }

    /// <summary>设备时间口径（设备系统时间按哪种时间走）。</summary>
    public enum DeviceClockMode
    {
        /// <summary>自动判定：按设备当前时间更接近本地时间还是 UTC 决定（默认，最安全）。</summary>
        Auto = 0,

        /// <summary>设备墙钟 = 平台本地时间（现场通常如此）。</summary>
        Local,

        /// <summary>设备墙钟 = UTC（设备时区配成 UTC / GMT 时）。</summary>
        Utc,
    }
}
