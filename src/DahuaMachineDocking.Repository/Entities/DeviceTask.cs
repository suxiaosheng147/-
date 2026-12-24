using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DahuaMachineDocking.Repository.Entities
{
    /// <summary>
    /// 设备消息任务类型。
    /// </summary>
    public enum DeviceTaskType
    {
        /// <summary>下发人员（含卡与人脸）</summary>
        PersonIssue,
        PersonDelete,
        CardIssue,
        CardDelete,
        FaceIssue,
        FaceDelete,
        DoorSetTime,
        WeekScheduleSet,
        HolidaySet,
        PersonPermission,
        DeviceInit,
        PersonBatch,
        CardBatch,
        FaceBatch,
        /// <summary>队列模式 · 普通同步人员</summary>
        PlatformPersonSync,
        /// <summary>队列模式 · 认证规则人员</summary>
        PlatformAuthPersonSync,
        /// <summary>队列模式 · 门禁</summary>
        PlatformDoorSync,
        /// <summary>队列模式 · 请假</summary>
        PlatformLeaveSync
    }

    /// <summary>
    /// 任务回执状态（落库为字符串）。
    /// </summary>
    public static class PlatformReceiptState
    {
        /// <summary>待回执：任务结束后由回执任务聚合并回传。</summary>
        public const string Pending = "Pending";

        /// <summary>已回执（成功发给平台）。</summary>
        public const string Sent = "Sent";

        /// <summary>回执失败（重试次数用尽）。</summary>
        public const string Failed = "Failed";
    }

    /// <summary>
    /// 设备消息任务状态
    /// </summary>
    public enum DeviceTaskStatus
    {
        /// <summary>已入队，待执行</summary>
        Pending,

        /// <summary>执行中</summary>
        Running,

        /// <summary>执行成功</summary>
        Succeeded,

        /// <summary>执行失败</summary>
        Failed,

        /// <summary>已取消（仅 Pending 可取消）</summary>
        Canceled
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
        /// 最大重试次数（临时性错误 / 设备离线时按此退避重试）
        /// </summary>
        [JsonPropertyName("maxAttempts")]
        public int MaxAttempts { get; set; } = 3;

        /// <summary>
        /// 下次可执行时间（设备离线退避）；null 表示立即可执行
        /// </summary>
        [JsonPropertyName("nextAttemptAt")]
        public DateTime? NextAttemptAt { get; set; }

        /// <summary>
        /// 任务来源标识（null = 调用方直接调接口创建）
        /// </summary>
        [JsonPropertyName("source")]
        public string? Source { get; set; }

        /// <summary>
        /// 可读描述（便于列表展示）
        /// </summary>
        [JsonPropertyName("description")]
        public string? Description { get; set; }

        /// <summary>
        /// 设备是否接受了本次操作（执行成功后有值）
        /// </summary>
        [JsonPropertyName("deviceSuccess")]
        public bool? DeviceSuccess { get; set; }

        /// <summary>
        /// 平台回执状态（队列模式）：null = 不参与回执；Pending = 待回执；Sent = 已回执；Failed = 回执失败。
        /// </summary>
        [JsonPropertyName("receiptState")]
        public string? ReceiptState { get; set; }

        /// <summary>
        /// 回执批次：一轮平台同步 = 一个批次，同批次任务全部结束后统一聚合成一条平台报文。
        /// </summary>
        [JsonPropertyName("receiptBatchId")]
        public string? ReceiptBatchId { get; set; }

        /// <summary>
        /// 回执通道（决定用哪个平台接口与报文），取值见 <see cref="PlatformSyncChannel"/>。
        /// </summary>
        [JsonPropertyName("receiptChannel")]
        public string? ReceiptChannel { get; set; }

        /// <summary>
        /// 回执元数据（平台数据 ID / DataType / 源 ID 等，JSON 落库）。
        /// </summary>
        [JsonIgnore]
        public string? ReceiptMetaJson { get; set; }

        /// <summary>回执尝试次数。</summary>
        [JsonPropertyName("receiptAttempts")]
        public int ReceiptAttempts { get; set; }

        /// <summary>下次允许回执的时间（回执失败后的退避）。</summary>
        [JsonPropertyName("receiptNextAttemptAt")]
        public DateTime? ReceiptNextAttemptAt { get; set; }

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
}
