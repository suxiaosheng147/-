namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 历史事件对账补漏配置（配置节 <c>Dahua:EventReconcile</c>）。
    ///
    /// <para>
    /// 实时回调会丢（网络抖动、进程重启、SDK 回调异常），对账按短间隔从设备侧的
    /// 门禁记录（<c>QueryDoorRecord</c>，即 SDK 的 FindRecord/FindNextRecord）增量拉一遍，
    /// 补进事件库并转发；与回调共用同一去重键，重复拉取不会产生重复行、也不会重复转发。
    /// </para>
    /// </summary>
    public sealed class AcsEventReconcileOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:EventReconcile";

        /// <summary>是否启用定时对账。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>定时对账间隔（秒）。</summary>
        public int IntervalSeconds { get; set; } = 300;

        /// <summary>首次对账（无上次记录）时的回看窗口（秒）。</summary>
        public int LookbackSeconds { get; set; } = 900;

        /// <summary>与上次对账时间的重叠（秒），防止边界事件漏采。</summary>
        public int OverlapSeconds { get; set; } = 60;

        /// <summary>
        /// 单设备单轮最多处理的批次（每批 20 条，受设备 <c>QueryDoorRecord</c> 内部分页大小限制）。
        /// 超出部分计入 <c>truncated</c>，下次对账会再次覆盖到。
        /// </summary>
        public int MaxPagesPerRun { get; set; } = 20;

        /// <summary>单轮最多处理的设备数。</summary>
        public int MaxDevicesPerRun { get; set; } = 100;

        /// <summary>设备白名单（设备 SN）；为空表示全部在线设备。</summary>
        public List<string> Devices { get; set; } = new();

        /// <summary>启动时是否先补一次（覆盖进程停机期间丢的事件）。</summary>
        public bool StartupBackfill { get; set; } = true;

        /// <summary>启动补账的回看小时数。</summary>
        public int StartupBackfillHours { get; set; } = 24;

        /// <summary>单设备单轮最多处理的事件条数（由 <see cref="MaxPagesPerRun"/> 推算）。</summary>
        public int MaxEventsPerRun => Math.Max(MaxPagesPerRun, 1) * 20;
    }
}
