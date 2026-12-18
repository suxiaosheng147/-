using DahuaMachineDocking.WebApi.Data.EventStore;
using DahuaMachineDocking.WebApi.Models.EventStore;
using System.Globalization;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件记录构造工具：统一去重键与业务编号规则
    ///
    /// <para>
    /// <b>去重键（跨通道一致）</b>：<c>{设备}:{人员}:{卡号}:{yyyyMMddHHmmss}</c>，
    /// 只用"实时回调 / 历史对账 / 手工补录"三条通道都能拿到的字段，否则同一事件会被重复入库
    /// </para>
    /// <para>
    /// <b>业务编号</b>（= 下游 <c>eventId</c>）：<c>{设备}_{人员}_{事件时间}</c>，
    /// 下游平台按它幂等，格式不能改
    /// </para>
    /// </summary>
    public static class AcsEventRecordFactory
    {
        /// <summary>来源：实时事件回调。</summary>
        public const string SourceSdk = "Sdk";

        /// <summary>来源：历史对账补漏。</summary>
        public const string SourceReconcile = "Reconcile";

        /// <summary>来源：手工补录。</summary>
        public const string SourceManual = "Manual";

        private static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        /// <summary>
        /// 序列化原始报文（设备侧结构体快照 / 设备查询记录）。
        /// <para>
        /// 统一 camelCase + 忽略 null，与手工补录通道写入的 <c>payload</c> 风格保持一致；
        /// 下游报文（<c>ForwardPayload</c>）走的是另一套序列化，不受影响。
        /// </para>
        /// </summary>
        public static string SerializeRaw<T>(T value)
            => JsonSerializer.Serialize(value, PayloadJsonOptions);

        /// <summary>
        /// 构造去重键（<c>{设备}:{人员}:{卡号}:{事件时间}</c>）
        /// <para>
        /// 不含门通道号与结果码：历史对账通道拿不到这些字段，算进去会让回调与对账算出不同的键 → 重复入库
        /// </para>
        /// </summary>
        public static string BuildDedupKey(
            string deviceId,
            int? userType,
            string? employeeNo,
            string? cardNo,
            DateTimeOffset eventTime)
            => string.Join(
                ':',
                (deviceId ?? string.Empty).Trim(),
                NormalizeUserType(userType),
                string.IsNullOrWhiteSpace(employeeNo) ? "-" : employeeNo.Trim(),
                NormalizeCardNo(cardNo),
                eventTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));

        /// <summary>构造业务事件编号（= 下游 <c>eventId</c>）。</summary>
        public static string BuildEventSerialNo(
            string deviceId,
            int? userType,
            string? employeeNo,
            DateTimeOffset eventTime)
            => $"{deviceId}_{userType ?? 0}_{employeeNo ?? string.Empty}_{eventTime:yyyyMMddHHmmss}";

        /// <summary>
        /// 人员类型归一化：null 与 0 视为同一取值，统一用 <c>-</c> 占位。
        /// <para>
        /// 实时回调通道保留原始 0，历史对账通道把 0 转成 null；若不去重同一事件会算出两个不同的键。
        /// 业务编号（<see cref="BuildEventSerialNo"/>）仍保留原始的 0/null，不受这里影响。
        /// </para>
        /// </summary>
        private static string NormalizeUserType(int? userType)
            => userType is null or <= 0 ? "-" : userType.Value.ToString(CultureInfo.InvariantCulture);

        /// <summary>卡号归一化：去空白、转大写；空值用 <c>-</c> 占位。</summary>
        public static string NormalizeCardNo(string? cardNo)
            => string.IsNullOrWhiteSpace(cardNo) ? "-" : cardNo.Trim().ToUpperInvariant();

        /// <summary>把设备上报的 16 进制卡号转成十进制字符串（失败返回 null）。</summary>
        public static string? ToDecimalCardNo(string? hexCardNo)
        {
            if (string.IsNullOrWhiteSpace(hexCardNo))
            {
                return null;
            }

            return long.TryParse(hexCardNo.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
                ? value.ToString(CultureInfo.InvariantCulture)
                : null;
        }

        /// <summary>把人员类型（1/2/3）还原成设备侧 UserID 前缀（10/20/30）。</summary>
        public static string? ToUserPrefix(int? userType)
            => userType switch
            {
                1 => "10",
                2 => "20",
                3 => "30",
                _ => null,
            };

        /// <summary>按手工补录请求构造事件记录。</summary>
        public static AcsEventRecord FromManual(AcsManualEventRequest request)
            => AcsEventEnvelope.FromManual(request).ToRecord();

        /// <summary>按上限截断文本，并返回字节数与是否截断。</summary>
        public static string? Truncate(string? text, int maxBytes, out int bytes, out bool truncated)
        {
            if (string.IsNullOrEmpty(text))
            {
                bytes = 0;
                truncated = false;
                return text;
            }

            bytes = System.Text.Encoding.UTF8.GetByteCount(text);

            if (maxBytes <= 0 || bytes <= maxBytes)
            {
                truncated = false;
                return text;
            }

            // 按字符截断，避免切断代理对；字节数按截断后的内容重新计算
            var keep = Math.Max(1, text.Length * maxBytes / bytes);
            var trimmed = text[..Math.Min(keep, text.Length)];
            bytes = System.Text.Encoding.UTF8.GetByteCount(trimmed);
            truncated = true;

            return trimmed;
        }
    }
}
