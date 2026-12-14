namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 设备交互（DeviceOps）配置（配置节 <c>Dahua:DeviceOps</c>）。
    ///
    /// <para>
    /// 只影响"调用外壳"（超时、慢调用阈值、错误分类、并发策略），
    /// <b>不影响</b>设备报文、参数与 SDK 调用语义；默认值全部沿用改造前的硬编码值。
    /// </para>
    /// </summary>
    public sealed class DeviceOpsOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:DeviceOps";

        /// <summary>慢调用告警阈值（毫秒）；改造前硬编码 3000。</summary>
        public int SlowCallThresholdMs { get; set; } = 3000;

        /// <summary>默认 SDK 调用超时（毫秒）；改造前多为 5000。</summary>
        public int DefaultTimeoutMs { get; set; } = 5000;

        /// <summary>查询类调用超时（毫秒）；改造前多为 10000。</summary>
        public int QueryTimeoutMs { get; set; } = 10000;

        /// <summary>图片下载超时（毫秒）。</summary>
        public int DownloadTimeoutMs { get; set; } = 10000;

        /// <summary>同一设备的 SDK 调用是否串行化（按设备粒度，跨设备并行）。</summary>
        public bool SerializePerDevice { get; set; } = true;

        /// <summary>批量操作单次最大条数（0 = 不限制）。</summary>
        public int MaxBatchSize { get; set; } = 50;

        /// <summary>
        /// 错误分类补充映射：<c>错误信息片段 → 分类名</c>（分类名取 <c>DeviceErrorCode</c>）。
        /// 优先于内置规则；用于现场遇到新错误码时无需改代码。
        /// </summary>
        public Dictionary<string, string> ErrorMap { get; set; } = new();

        /// <summary>
        /// 连续可重试失败（离线/超时/忙）达到该次数后，会话标记为"降级"：
        /// 后续调用快速失败（不再等满超时），直到探活成功或调用成功自动恢复。
        /// </summary>
        public int DegradedAfterFailures { get; set; } = 3;

        /// <summary>
        /// 手工标注的设备能力（设备 SN → 不支持的能力名列表）。
        /// 能力名：<c>Face</c> / <c>Permission</c> / <c>WeekPlan</c> / <c>HolidayPlan</c> / <c>Init</c>。
        /// 留空则由运行期学习（调用返回"不支持"时自动记录）。
        /// </summary>
        public Dictionary<string, string[]> UnsupportedCapabilities { get; set; } = new();
    }
}
