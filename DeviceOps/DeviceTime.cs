namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备时间 ↔ 平台时间的唯一入口。
    ///
    /// <para>
    /// 设备上报的是 UTC 墙钟（SDK 结构体里的 <c>stuTime</c> / <c>UTC</c>），
    /// 现场平台按本地时间展示。改造前是硬编码 <c>AddHours(8)</c>（两处），
    /// 现在统一走这里，偏移量由 <c>Dahua:Time:TimeZone</c> 决定（启动时配置一次）。
    /// </para>
    /// <para>
    /// <b>只影响时间换算，不改变设备上报的任何字段与格式。</b>
    /// </para>
    /// </summary>
    public static class DeviceTime
    {
        /// <summary>默认偏移（UTC+8，与改造前硬编码一致）。</summary>
        public static readonly TimeSpan DefaultOffset = TimeSpan.FromHours(8);

        /// <summary>当前偏移量（启动时由 <c>Dahua:Time:TimeZone</c> 设置）。</summary>
        public static TimeSpan Offset { get; private set; } = DefaultOffset;

        /// <summary>配置偏移量（应用启动时调用一次）。</summary>
        public static void Configure(TimeSpan offset)
        {
            if (offset > TimeSpan.FromHours(14) || offset < TimeSpan.FromHours(-12))
            {
                throw new ArgumentOutOfRangeException(nameof(offset), offset, "设备时间偏移超出合理范围（-12h ~ +14h）");
            }

            Offset = offset;
        }

        /// <summary>设备 UTC 时间 → 平台本地时间（替代原来的 <c>AddHours(8)</c>）。</summary>
        public static DateTime ToLocal(DateTime deviceUtc)
            => DateTime.SpecifyKind(deviceUtc, DateTimeKind.Unspecified).Add(Offset);

        /// <summary>设备 UTC 时间 → 带偏移的 <see cref="DateTimeOffset"/>。</summary>
        public static DateTimeOffset ToOffset(DateTime deviceUtc)
            => new(DateTime.SpecifyKind(deviceUtc, DateTimeKind.Unspecified).Add(Offset), Offset);

        /// <summary>平台本地时间 → 设备 UTC 时间（下发查询条件时使用）。</summary>
        public static DateTime ToDevice(DateTime localTime)
            => DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified).Subtract(Offset);

        /// <summary>解析设备侧时间字符串（<c>yyyy-MM-dd HH:mm:ss</c>，设备 <b>UTC</b> 墙钟），失败取当前时间。</summary>
        public static DateTimeOffset ParseDeviceTime(string? text)
            => DateTime.TryParse(text, out var parsed) ? ToOffset(parsed) : DateTimeOffset.Now;

        /// <summary>
        /// 解析平台本地时间字符串（<c>yyyy-MM-dd HH:mm:ss</c>，<b>已经是本地时间</b>，不再加偏移），失败返回 null
        /// <para>
        /// 用于 <c>Events.data.Time</c>：实时回调与对账通道写入前都已用 <see cref="ToLocal"/> 转过，
        /// 若再按 <see cref="ParseDeviceTime"/> 加一次偏移，库里的 <c>EventTime</c> 会多出一个时区的量
        /// </para>
        /// </summary>
        public static DateTimeOffset? ParseLocalText(string? text)
            => DateTime.TryParse(text, out var parsed)
                ? new DateTimeOffset(DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified), Offset)
                : null;
    }
}
