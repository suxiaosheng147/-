using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 设备消息任务类型
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum DeviceTaskType
    {
        /// <summary>下发人员（含卡与人脸）</summary>
        PersonIssue,

        /// <summary>删除人员</summary>
        PersonDelete,

        /// <summary>下发卡</summary>
        CardIssue,

        /// <summary>删除卡</summary>
        CardDelete,

        /// <summary>下发人脸</summary>
        FaceIssue,

        /// <summary>删除人脸</summary>
        FaceDelete,

        /// <summary>设置门禁时间/计划</summary>
        DoorSetTime,

        /// <summary>设置周计划（门禁时间计划模板）</summary>
        WeekScheduleSet,

        /// <summary>设置假日组 + 假日计划</summary>
        HolidaySet,

        /// <summary>修改人员门权限</summary>
        PersonPermission,

        /// <summary>设备全量初始化</summary>
        DeviceInit
    }

    /// <summary>
    /// 设备消息任务状态
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum DeviceTaskStatus
    {
        /// <summary>已入队，待执行</summary>
        Pending,

        /// <summary>执行中</summary>
        Running,

        /// <summary>执行成功</summary>
        Succeeded,

        /// <summary>执行失败</summary>
        Failed
    }

    /// <summary>
    /// 设备消息任务（持久化到 SQLite / SQL Server）。
    /// 下发类接口不再同步阻塞等待设备响应，而是入队并立即返回 TaskId，之后可用 TaskId 查询执行详情。
    /// </summary>
    public class DeviceTask
    {
        /// <summary>
        /// 任务标识（用于后续查询任务详情）
        /// </summary>
        [JsonPropertyName("taskId")]
        public string TaskId { get; set; } = string.Empty;

        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）
        /// </summary>
        [JsonPropertyName("deviceSn")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 任务类型
        /// </summary>
        [JsonPropertyName("taskType")]
        public DeviceTaskType TaskType { get; set; }

        /// <summary>
        /// 任务状态
        /// </summary>
        [JsonPropertyName("status")]
        public DeviceTaskStatus Status { get; set; } = DeviceTaskStatus.Pending;

        /// <summary>
        /// 入队时的原始请求参数（落库为 JSON 文本）
        /// </summary>
        [JsonIgnore]
        public string? PayloadJson { get; set; }

        /// <summary>
        /// 执行结果数据（落库为 JSON 文本）
        /// </summary>
        [JsonIgnore]
        public string? ResultJson { get; set; }

        /// <summary>
        /// 失败原因（成功时为空）
        /// </summary>
        [JsonPropertyName("errorMessage")]
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// 已尝试执行次数
        /// </summary>
        [JsonPropertyName("attempts")]
        public int Attempts { get; set; }

        /// <summary>
        /// 入队时间
        /// </summary>
        [JsonPropertyName("createdAt")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// 开始执行时间
        /// </summary>
        [JsonPropertyName("startedAt")]
        public DateTime? StartedAt { get; set; }

        /// <summary>
        /// 执行结束时间
        /// </summary>
        [JsonPropertyName("finishedAt")]
        public DateTime? FinishedAt { get; set; }

        /// <summary>
        /// 执行耗时（毫秒）
        /// </summary>
        [JsonPropertyName("elapsedMs")]
        public double? ElapsedMs { get; set; }

        /// <summary>
        /// 入队时的原始请求参数（对外输出时展开为 JSON 对象）
        /// </summary>
        [NotMapped]
        [JsonPropertyName("payload")]
        public JsonElement? Payload
        {
            get => string.IsNullOrWhiteSpace(PayloadJson)
                ? null
                : JsonSerializer.Deserialize<JsonElement>(PayloadJson);
            set => PayloadJson = value.HasValue ? value.Value.GetRawText() : null;
        }

        /// <summary>
        /// 执行结果数据（对外输出时展开为 JSON 对象）
        /// </summary>
        [NotMapped]
        [JsonPropertyName("result")]
        public JsonElement? Result
        {
            get => string.IsNullOrWhiteSpace(ResultJson)
                ? null
                : JsonSerializer.Deserialize<JsonElement>(ResultJson);
            set => ResultJson = value.HasValue ? value.Value.GetRawText() : null;
        }
    }

    /// <summary>
    /// 入队成功后立即返回的任务凭据
    /// </summary>
    public class EnqueueTaskResult
    {
        /// <summary>
        /// 任务标识
        /// </summary>
        public string TaskId { get; set; } = string.Empty;

        /// <summary>
        /// 设备标识
        /// </summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 任务类型
        /// </summary>
        public DeviceTaskType TaskType { get; set; }

        /// <summary>
        /// 任务当前状态（入队后通常是 Pending）
        /// </summary>
        public DeviceTaskStatus Status { get; set; }

        /// <summary>
        /// 任务详情查询地址
        /// </summary>
        public string DetailUrl { get; set; } = string.Empty;
    }
}
