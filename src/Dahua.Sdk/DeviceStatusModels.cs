namespace DahuaMachineDocking.Sdk
{
    /// <summary>门禁运行状态（对外枚举，避免暴露 SDK 枚举）。</summary>
    public enum DoorRunningState
    {
        /// <summary>正常（按时间段开关）。</summary>
        Normal,

        /// <summary>常开（门一直开着，远程开门/刷卡无效）。</summary>
        AlwaysOpen,

        /// <summary>常闭（门一直锁着，远程开门/刷卡无效）。</summary>
        AlwaysClose,
    }

    /// <summary>在线设备条目。</summary>
    public sealed class DeviceItemModel
    {
        /// <summary>设备标识（SN / 平台机器编号）。</summary>
        public string DeviceSn { get; init; } = string.Empty;

        /// <summary>设备 IP。</summary>
        public string Ip { get; init; } = string.Empty;

        /// <summary>注册端口（设备侧）。</summary>
        public string Port { get; init; } = string.Empty;

        /// <summary>是否在线（登录句柄有效）。</summary>
        public bool Online { get; init; }

        /// <summary>上线时间。</summary>
        public DateTime? LinkTime { get; init; }

        /// <summary>设备管理员 ID。</summary>
        public string? AdminId { get; init; }

        /// <summary>设备管理员名称。</summary>
        public string? AdminName { get; init; }

        /// <summary>实时事件（刷脸/门禁）订阅状态。</summary>
        public EventSubscriptionStatus? EventSubscription { get; init; }
    }

    /// <summary>设备列表。</summary>
    public sealed class DeviceListModel
    {
        /// <summary>设备数量。</summary>
        public int Count { get; set; }

        /// <summary>设备列表。</summary>
        public List<DeviceItemModel> Items { get; set; } = new();
    }

    /// <summary>实时事件订阅状态（供 /api/devices 查看事件监听是否仍然有效）。</summary>
    public sealed class EventSubscriptionStatus
    {
        /// <summary>是否已订阅实时事件。</summary>
        public bool Subscribed { get; init; }

        /// <summary>最近一次订阅/重订时间（UTC）。</summary>
        public DateTime? LastRenewedAt { get; init; }

        /// <summary>最近一次收到门禁事件的时间（UTC）。</summary>
        public DateTime? LastEventAt { get; init; }
    }

    /// <summary>SDK 运行状态。</summary>
    public sealed class SdkStatusModel
    {
        /// <summary>SDK 是否初始化成功。</summary>
        public bool Initialized { get; init; }

        /// <summary>设备注册监听句柄（0 = 未监听）。</summary>
        public long ListenHandle { get; init; }

        /// <summary>监听地址。</summary>
        public string ListenAddress { get; init; } = string.Empty;

        /// <summary>监听端口。</summary>
        public int ListenPort { get; init; }

        /// <summary>在线设备数。</summary>
        public int OnlineDevices { get; init; }

        /// <summary>在线设备标识。</summary>
        public List<string> Devices { get; init; } = new();

        /// <summary>进程启动时长（秒）。</summary>
        public long UptimeSeconds { get; init; }
    }
}
