namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 队列模式配置（配置节 <c>Platform:KrSetting:QueueMode</c>）。
    ///
    /// <para>
    /// 开启后人员 / 门禁 / 请假的设备写操作先落库到任务库（<c>DeviceTaskQueue</c>），
    /// 由后台任务消费者异步下发；平台回执由 <c>KrSetting/Jobs/KrPlatformReceiptJob</c> 在同一批任务全部结束后
    /// 聚合成平台要求的报文再回传。<b>入队失败仍立即回执失败</b>，平台不会因为入队异常而卡住。
    /// </para>
    /// </summary>
    public sealed class KrSettingQueueModeOptions
    {
        /// <summary>配置节名（相对于 <c>Platform:KrSetting</c>）。</summary>
        public const string SectionName = "QueueMode";

        /// <summary>完整配置路径。</summary>
        public const string FullSectionName = "Platform:KrSetting:QueueMode";

        /// <summary>是否启用队列模式。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// 回执等待上限（分钟）：同一批任务超过该时长仍未全部结束，
        /// 就按当前结果回执（未结束的任务按失败回执），避免设备长期离线把回执无限期拖住。
        /// </summary>
        public int ReceiptTimeoutMinutes { get; set; } = 60;

        /// <summary>单轮回执最多处理的任务条数。</summary>
        public int ReceiptBatchSize { get; set; } = 500;

        /// <summary>回执失败后的重试间隔基数（秒），第 N 次重试前等待 N×该值。</summary>
        public int ReceiptRetrySeconds { get; set; } = 60;

        /// <summary>回执最大尝试次数（含首次），超限后置为失败并停止重试。</summary>
        public int ReceiptMaxAttempts { get; set; } = 5;
    }

    /// <summary>
    /// KrSetting 平台特有的定时任务 Cron 配置键（位于 <c>Platform:KrSetting:Crontab</c>）。
    /// </summary>
    public static class KrSettingCrontabKeys
    {
        /// <summary>设备信息同步定时器（认证规则/人员/卡/人脸/门禁）。</summary>
        public const string SyncDevices = "Platform:KrSetting:Crontab:SyncDevices";

        /// <summary>队列模式平台回执。</summary>
        public const string PlatformReceipt = "Platform:KrSetting:Crontab:PlatformReceipt";

        /// <summary>远程服务配置上报：设备 → 平台远程主机绑定。</summary>
        public const string RemoteServiceConfig = "Platform:KrSetting:Crontab:RemoteServiceConfig";
    }
}
