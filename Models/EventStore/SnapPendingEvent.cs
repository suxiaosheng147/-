namespace DahuaMachineDocking.WebApi.Models.EventStore
{
    /// <summary>暂存记录的派发状态</summary>
    public static class SnapPendingStatus
    {
        /// <summary>待派发（回调已落库，尚未组装/入队）</summary>
        public const string Pending = "Pending";

        /// <summary>已派发（图片已落最终目录、事件已入队）</summary>
        public const string Done = "Done";

        /// <summary>派发失败（重试次数用尽）</summary>
        public const string Failed = "Failed";
    }

    /// <summary>
    /// 抓拍事件暂存记录（表 <c>SnapPendingEvents</c>，与事件库同库）
    ///
    /// <para>
    /// SDK 回调线程只写这张表 + 暂存图片，<b>不做</b>图片落盘到最终目录、不组装报文、不入队；
    /// 后台派发服务取到记录后，用同一行的 <see cref="InfoJson"/> 与 <see cref="PicturePath"/>
    /// 还原出事件结构体与图片字节，保证 <c>info</c> 与 <c>pic</c> 严格一一对应
    /// </para>
    /// </summary>
    public sealed class SnapPendingEvent
    {
        /// <summary>自增主键（派发按此升序，保证事件顺序）</summary>
        public long Id { get; set; }

        /// <summary>设备标识（MachineSN）</summary>
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>事件结构体快照（<c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> 的关键字段，JSON）</summary>
        public string InfoJson { get; set; } = string.Empty;

        /// <summary>暂存图片路径（相对程序目录；无图为 null）</summary>
        public string? PicturePath { get; set; }

        /// <summary>暂存图片字节数（排查用）</summary>
        public int PictureBytes { get; set; }

        /// <summary>派发状态：<see cref="SnapPendingStatus"/></summary>
        public string Status { get; set; } = SnapPendingStatus.Pending;

        /// <summary>已尝试派发次数</summary>
        public int Attempts { get; set; }

        /// <summary>最近一次失败原因</summary>
        public string? ErrorMessage { get; set; }

        /// <summary>派发后图片的最终落盘路径（成功后有值）</summary>
        public string? ResultPicturePath { get; set; }

        /// <summary>派发后组装出的事件报文（排查用）</summary>
        public string? EventsJson { get; set; }

        /// <summary>回调收到时间</summary>
        public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.Now;

        /// <summary>派发完成时间</summary>
        public DateTimeOffset? DispatchedAt { get; set; }
    }
}
