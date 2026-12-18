namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 媒体目录（抓拍图）清理配置（配置节 <c>Dahua:MediaCleanup</c>）。
    ///
    /// <para>
    /// 设备抓拍图按 <c>{Settings:PicturePath}\{设备SN}\{yyyyMMdd}\*.jpg</c> 落盘，
    /// 每天每人一张、只增不删；这里按"保留天数 + 总容量上限"两道闸门清理。
    /// </para>
    /// </summary>
    public sealed class MediaCleanupOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:MediaCleanup";

        /// <summary>是否启用媒体目录清理。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// 要清理的目录列表；留空时使用 <c>Settings:PicturePath</c>（抓拍图根目录）。
        /// 相对路径按程序目录解析。
        /// </summary>
        public List<string> Directories { get; set; } = new();

        /// <summary>保留天数：日期目录（yyyyMMdd）最后写入超过该天数即整组删除。</summary>
        public int RetentionDays { get; set; } = 30;

        /// <summary>目录总容量上限（字节，默认 20GB）；超限时按最旧日期目录优先删除。0 = 不限。</summary>
        public long MaxBytes { get; set; } = 20L * 1024 * 1024 * 1024;

        /// <summary>清理扫描间隔（小时）。</summary>
        public int CleanupIntervalHours { get; set; } = 12;
    }
}
