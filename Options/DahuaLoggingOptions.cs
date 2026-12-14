namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 日志与清理配置（配置节 <c>Dahua:Logging</c>）。
    ///
    /// <para>
    /// 应用日志（ILogger / 历史 LogHelper）统一走 log4net（<c>log4net.config</c>）；
    /// 这里只管：大华 SDK 原生日志开关、日志目录保留与清理。
    /// </para>
    /// </summary>
    public sealed class DahuaLoggingOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:Logging";

        /// <summary>是否开启大华 SDK 原生日志（<c>NETClient.LogOpen</c>）。</summary>
        public bool EnableSdkLog { get; set; } = true;

        /// <summary>SDK 日志目录（相对程序目录）。</summary>
        public string SdkLogDirectory { get; set; } = "./logs/sdk/";

        /// <summary>单个 SDK 日志文件大小（字节，默认 5MB）。</summary>
        public uint SdkLogFileSize { get; set; } = 5 * 1024 * 1024;

        /// <summary>SDK 日志滚动文件个数。</summary>
        public uint SdkLogFileCount { get; set; } = 10;

        /// <summary>日志保留天数（应用日志目录 + SDK 日志目录）。</summary>
        public int RetentionDays { get; set; } = 7;

        /// <summary>清理扫描间隔（小时）。</summary>
        public int CleanupIntervalHours { get; set; } = 6;
    }
}
