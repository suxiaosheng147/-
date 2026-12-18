namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 日志与清理配置（配置节 <c>Dahua:Logging</c>）。
    ///
    /// <para>
    /// 应用日志（ILogger / 历史 LogHelper）统一走 <b>NLog</b>（<c>nlog.config</c>）；
    /// 这里管：日志根目录与配置文件位置、大华 SDK 原生日志开关、保留与清理。
    /// </para>
    /// </summary>
    public sealed class DahuaLoggingOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:Logging";

        /// <summary>NLog 默认配置文件名（随项目复制到输出目录）。</summary>
        public const string DefaultConfigFile = "nlog.config";

        /// <summary>
        /// NLog 配置文件：相对路径会在「内容根目录」和「程序目录」下依次查找；
        /// 留空用 <see cref="DefaultConfigFile"/>；文件缺失或写坏时退回代码内置的等价默认配置。
        /// </summary>
        public string ConfigFile { get; set; } = DefaultConfigFile;

        /// <summary>
        /// 日志根目录：业务日志落 <c>&lt;Directory&gt;/log/&lt;类名&gt;/&lt;yyyy-MM-dd&gt;/&lt;HH&gt;.log</c>，
        /// 宿主日志落 <c>&lt;Directory&gt;/log/&lt;yyyy-MM-dd&gt;/app.log</c>。
        /// 留空用 <c>&lt;程序目录&gt;/logs</c>；相对路径按程序目录解析。
        /// </summary>
        public string Directory { get; set; } = string.Empty;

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
