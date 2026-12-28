namespace DahuaMachineDocking.Repository.Entities{
    /// <summary>KR 平台回执状态（落库为字符串）。</summary>
    public static class KrReceiptState
    {
        /// <summary>待回执：任务结束后由回执任务聚合并回传。</summary>
        public const string Pending = "Pending";

        /// <summary>已回执（成功发给平台）。</summary>
        public const string Sent = "Sent";

        /// <summary>回执失败（重试次数用尽）。</summary>
        public const string Failed = "Failed";
    }

    /// <summary>
    /// KrSetting 平台回执登记（KR 平台独有，存放于独立的回执库，不混入通用设备任务表）。
    /// 通过 <see cref="TaskId"/> 关联 <see cref="DeviceTask"/>，由回执任务按批次聚合后回传平台。
    /// </summary>
    public sealed class KrPlatformReceipt
    {
        /// <summary>回执登记标识。</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>关联的设备消息任务标识。</summary>
        public string TaskId { get; set; } = string.Empty;

        /// <summary>回执批次：一轮平台同步 = 一个批次。</summary>
        public string BatchId { get; set; } = string.Empty;

        /// <summary>平台适配器标识（Platform:Provider）。</summary>
        public string ProviderId { get; set; } = string.Empty;

        /// <summary>回执通道（决定用哪个平台接口与报文：PersonNormal / PersonAuthRule / DoorNormal / ...）。</summary>
        public string Channel { get; set; } = string.Empty;

        /// <summary>
        /// 在途命令去重指纹（唯一占位，算不出指纹时留空 = 不去重）。
        /// 回执发出（Sent / Failed）后置空释放，同一命令后续可重新入队。
        /// </summary>
        public string? DedupKey { get; set; }

        /// <summary>回执状态：<see cref="KrReceiptState"/>。</summary>
        public string State { get; set; } = KrReceiptState.Pending;

        /// <summary>回执元数据（平台数据 ID / DataType / 源 ID 等，JSON 落库）。</summary>
        public string? MetaJson { get; set; }

        /// <summary>回执尝试次数。</summary>
        public int Attempts { get; set; }

        /// <summary>下次允许回执的时间（回执失败后的退避）。</summary>
        public DateTime? NextAttemptAt { get; set; }

        /// <summary>创建时间。</summary>
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>最后更新时间。</summary>
        public DateTime? UpdatedAt { get; set; }
    }
}
