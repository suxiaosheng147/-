namespace DahuaMachineDocking.Repository.Options
{
    /// <summary>
    /// 平台时间基准（配置节 <c>Dahua:Time</c>）。
    ///
    /// 设备侧上报的事件时间是"墙上时间"（设备本地时间），平台不做时区换算；
    /// 事件库里的时间统一按 UTC ticks 存储，读出时用本配置的时区还原偏移，
    /// 保证换库（SQLite / MySQL / SQL Server）后查询结果一致。
    ///
    /// 注意：<b>不影响设备侧的时间修正逻辑</b>（<c>DahuaSdkService.ResolveEventTime</c> 仍是 UTC+8），
    /// 这里只决定"库里存的时间怎么显示"。
    /// </summary>
    public sealed class DahuaTimeOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:Time";

        /// <summary>默认时区（Windows 时区 ID）。</summary>
        public const string DefaultTimeZoneId = "China Standard Time";

        /// <summary>时区 ID：Windows 用 "China Standard Time"，Linux / 容器可用 "Asia/Shanghai"。</summary>
        public string TimeZone { get; set; } = DefaultTimeZoneId;

        /// <summary>解析失败时的兜底偏移（UTC+8，即现场实际时区）。</summary>
        public static readonly TimeSpan DefaultOffset = TimeSpan.FromHours(8);

        /// <summary>解析时区偏移；配置为空 / 无法识别时按 UTC+8 兜底。</summary>
        public TimeSpan ResolveOffset()
        {
            if (string.IsNullOrWhiteSpace(TimeZone))
            {
                return DefaultOffset;
            }

            foreach (var id in CandidateIds(TimeZone.Trim()))
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id).BaseUtcOffset;
                }
                catch (TimeZoneNotFoundException)
                {
                    // 换下一个候选
                }
                catch (InvalidTimeZoneException)
                {
                    // 换下一个候选
                }
            }

            return DefaultOffset;
        }

        /// <summary>Windows / IANA 时区 ID 互换兜底（避免部署到 Linux 后找不到 ID）。</summary>
        private static IEnumerable<string> CandidateIds(string id)
        {
            yield return id;

            if (string.Equals(id, "China Standard Time", StringComparison.OrdinalIgnoreCase))
            {
                yield return "Asia/Shanghai";
            }
            else if (string.Equals(id, "Asia/Shanghai", StringComparison.OrdinalIgnoreCase))
            {
                yield return "China Standard Time";
            }
        }
    }
}
