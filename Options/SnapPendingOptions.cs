namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 抓拍事件暂存配置（配置节 <c>Dahua:SnapPending</c>）
    ///
    /// <para>
    /// SDK 回调（<c>OnAnalyzerData</c>）不再直接组装报文+入队，而是先落一条暂存记录
    /// （事件结构体 <c>info</c> JSON + 暂存图片路径），由后台
    /// <c>SnapPendingDispatchService</c> 按配置周期取出、调用 <c>SnapEventDispatcher</c>
    /// 完成"图片落最终目录 → 组装 Events → 入队 → 入库/转发"
    /// </para>
    /// <para>
    /// <c>Enabled=false</c> 时回到改造前的行为：回调里直接处理（存图 + 组装 + 入队）
    /// </para>
    /// </summary>
    public sealed class SnapPendingOptions
    {
        /// <summary>配置节名</summary>
        public const string SectionName = "Dahua:SnapPending";

        /// <summary>是否启用暂存模式（默认启用）</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>暂存图片目录（相对程序目录；落最终目录后删除）</summary>
        public string StagingDirectory { get; set; } = "./storage/snap-pending/";

        /// <summary>单次派发最多取多少条暂存记录</summary>
        public int BatchSize { get; set; } = 50;

        /// <summary>派发轮询间隔（毫秒）</summary>
        public int PollIntervalMs { get; set; } = 2000;

        /// <summary>单条暂存记录的最大派发尝试次数（超过置 <c>Failed</c> 并停止）</summary>
        public int MaxAttempts { get; set; } = 5;

        /// <summary>已处理（Done / Failed）记录与遗留暂存图的保留天数（0 = 不清理）</summary>
        public int RetainDays { get; set; } = 3;
    }
}
