namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 日志与清理配置（配置节 <c>Dahua:Logging</c>）。
    ///
    /// <para>
    /// 应用日志（ILogger / LogHelper）统一走 <b>NLog</b>（<c>nlog.config</c>）落 app.log；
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
        /// 日志根目录：应用日志落 <c>&lt;Directory&gt;/log/&lt;yyyy-MM-dd&gt;/app.log</c>，
        /// SDK 原生日志落 <c>&lt;Directory&gt;/sdk/</c>（见 <see cref="SdkLogDirectory"/>）。
        /// 留空用 <c>&lt;程序目录&gt;/logs</c>；相对路径按程序目录解析。
        /// </summary>
        public string Directory { get; set; } = string.Empty;

        /// <summary>是否开启大华 SDK 原生日志（<c>NETClient.LogOpen</c>）。</summary>
        public bool EnableSdkLog { get; set; } = true;

        /// <summary>默认 SDK 日志目录名（相对日志根目录）。</summary>
        public const string DefaultSdkLogDirectory = "sdk";

        /// <summary>SDK 日志目录名（相对日志根目录 <see cref="Directory"/>）。</summary>
        public string SdkLogDirectory { get; set; } = DefaultSdkLogDirectory;

        /// <summary>解析 SDK 日志目录为绝对路径（相对日志根目录）。</summary>
        public string ResolveSdkLogDirectory()
            => Path.GetFullPath(
                string.IsNullOrWhiteSpace(SdkLogDirectory) ? DefaultSdkLogDirectory : SdkLogDirectory,
                ResolveLogRoot());

        /// <summary>日志根目录：留空用程序目录下 logs；相对路径按程序目录解析。</summary>
        public string ResolveLogRoot()
            => string.IsNullOrWhiteSpace(Directory)
                ? Path.Combine(AppContext.BaseDirectory, "logs")
                : Path.GetFullPath(Directory, AppContext.BaseDirectory);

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
