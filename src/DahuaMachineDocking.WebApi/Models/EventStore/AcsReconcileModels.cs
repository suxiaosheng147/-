namespace DahuaMachineDocking.WebApi.Models.EventStore
{
    /// <summary>单台设备的对账结果。</summary>
    public sealed class AcsReconcileDeviceResult
    {
        /// <summary>设备标识。</summary>
        public string DeviceId { get; init; } = string.Empty;

        /// <summary>本次查询区间起点。</summary>
        public DateTimeOffset From { get; init; }

        /// <summary>本次查询区间终点。</summary>
        public DateTimeOffset To { get; init; }

        /// <summary>设备返回的事件条数。</summary>
        public int Count { get; init; }

        /// <summary>成功投递进事件的条数。</summary>
        public int Published { get; init; }

        /// <summary>设备返回的报警记录条数。</summary>
        public int Alarms { get; init; }

        /// <summary>成功投递进事件的报警记录条数。</summary>
        public int AlarmsPublished { get; init; }

        /// <summary>超出单轮上限被截断。</summary>
        public bool Truncated { get; init; }

        /// <summary>失败原因（成功时为 null）。</summary>
        public string? Error { get; init; }
    }

    /// <summary>一次对账的汇总结果。</summary>
    public sealed class AcsReconcileResult
    {
        /// <summary>处理的设备数。</summary>
        public int Devices { get; init; }

        /// <summary>设备返回的事件总数。</summary>
        public int Events { get; init; }

        /// <summary>投递进事件的条数。</summary>
        public int Published { get; init; }

        /// <summary>设备返回的报警记录总数。</summary>
        public int Alarms { get; init; }

        /// <summary>投递进事件的报警记录条数。</summary>
        public int AlarmsPublished { get; init; }

        /// <summary>耗时（毫秒）。</summary>
        public long ElapsedMs { get; init; }

        /// <summary>逐设备明细。</summary>
        public List<AcsReconcileDeviceResult> Items { get; init; } = new();
    }
}
