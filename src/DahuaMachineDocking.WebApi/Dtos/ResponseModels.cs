namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 在线设备信息
    /// </summary>
    public class DeviceInfoModel
    {
        /// <summary>设备标识（设备 SN / 平台机器编号）</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>设备 IP</summary>
        public string? Ip { get; set; }

        /// <summary>设备端口</summary>
        public string? Port { get; set; }

        /// <summary>是否在线</summary>
        public bool Online { get; set; }

        /// <summary>本次上线时间</summary>
        public DateTime? LinkTime { get; set; }

        /// <summary>设备管理员ID（全量初始化时下发）</summary>
        public string? AdminId { get; set; }

        /// <summary>设备管理员名称（全量初始化时下发）</summary>
        public string? AdminName { get; set; }
    }

    /// <summary>
    /// 在线设备列表结果
    /// </summary>
    public class DeviceListResult
    {
        /// <summary>在线设备数</summary>
        public int Count { get; set; }

        /// <summary>设备列表</summary>
        public List<DeviceInfoModel> Items { get; set; } = new();
    }

    /// <summary>
    /// 设备卡列表结果
    /// </summary>
    public class CardListResult
    {
        /// <summary>设备标识（设备 SN / 平台机器编号）</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>卡数量</summary>
        public int Count { get; set; }

        /// <summary>卡列表</summary>
        public List<CardInfoModel> Items { get; set; } = new();
    }

    /// <summary>
    /// 考勤（门禁记录）查询结果
    /// </summary>
    public class AttendanceQueryResult
    {
        /// <summary>设备标识（设备 SN / 平台机器编号）</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>查询开始时间</summary>
        public DateTime StartTime { get; set; }

        /// <summary>查询结束时间</summary>
        public DateTime EndTime { get; set; }

        /// <summary>记录条数</summary>
        public int Count { get; set; }

        /// <summary>门禁记录明细</summary>
        public List<Events> Records { get; set; } = new();
    }

    /// <summary>
    /// 任务列表结果
    /// </summary>
    public class TaskListResult
    {
        /// <summary>任务数量</summary>
        public int Count { get; set; }

        /// <summary>任务列表</summary>
        public List<DeviceTask> Items { get; set; } = new();
    }

    /// <summary>回执重发结果（队列模式）</summary>
    public class ReceiptRetryResult
    {
        /// <summary>本次重置为"待回执"的任务条数</summary>
        public int Reset { get; set; }
    }

    /// <summary>
    /// 任务执行结果明细（随任务详情返回，具体字段视任务类型而定）
    /// </summary>
    public class TaskResultData    {
        /// <summary>设备标识（设备 SN / 平台机器编号）</summary>
        public string? DeviceSn { get; set; }

        /// <summary>平台人员ID</summary>
        public int? PersonId { get; set; }

        /// <summary>设备侧用户ID（形如 10123-SN001）</summary>
        public string? UserId { get; set; }

        /// <summary>卡号（十进制）</summary>
        public string? CardId { get; set; }

        /// <summary>门禁组号</summary>
        public int? GroupId { get; set; }

        /// <summary>本次设置的门序号</summary>
        public List<int>? Doors { get; set; }

        /// <summary>设备返回的开门记录数（考勤类任务）</summary>
        public int? RecordCount { get; set; }

        /// <summary>明细错误列表（设备侧逐项返回的失败原因）</summary>
        public List<returnErrorModel>? Errors { get; set; }
    }
}
