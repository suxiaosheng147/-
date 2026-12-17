using DahuaMachineDocking.WebApi.Services.EventPipeline;

namespace DahuaMachineDocking.WebApi.Models.EventStore
{
    /// <summary>事件类型字典项</summary>
    public sealed record AcsEventTypeItem(int Code, string Name, string Category);

    /// <summary>
    /// 事件类型字典（字段按大华）
    ///
    /// <para>
    /// 业务事件码 <see cref="EventTypes"/>（196893 / 198914）是转发给下游的平台协议码，保持不变；
    /// 其余维度全部来自大华枚举：开门方式（<c>emOpenMethod</c>）、开门操作码（<c>nErrorCode</c>）、
    /// 进出方向（<c>emEventType</c>），码表由 <c>AccessControlOpenMethods</c> / <c>AccessControlErrorCodes</c> 提供
    /// </para>
    /// </summary>
    public static class AcsEventTypeDictionary
    {
        /// <summary>业务事件类型码（转发给下游的 <c>Events.eventType</c>）</summary>
        public static readonly IReadOnlyList<AcsEventTypeItem> EventTypes = new List<AcsEventTypeItem>
        {
            new(196893, "人脸认证通过", "eventType"),
            new(198914, "合法卡比对通过", "eventType"),
        };

        /// <summary>进出方向（<c>emEventType</c>）</summary>
        public static readonly IReadOnlyList<AcsEventTypeItem> Directions = new List<AcsEventTypeItem>
        {
            new(0, "未知", "direction"),
            new(1, "进", "direction"),
            new(2, "出", "direction"),
        };

        /// <summary>事件主类型（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件）</summary>
        public static readonly IReadOnlyList<AcsEventTypeItem> Majors = new List<AcsEventTypeItem>
        {
            new(0, "未分类", "major"),
            new(1, "报警", "major"),
            new(2, "异常", "major"),
            new(3, "操作", "major"),
            new(4, "事件（报警主机）", "major"),
            new(5, "门禁事件", "major"),
        };

        /// <summary>按业务事件码取名称</summary>
        public static string? DescribeEventType(string? code)
        {
            if (string.IsNullOrWhiteSpace(code) || !int.TryParse(code, out var value))
            {
                return null;
            }

            return EventTypes.FirstOrDefault(item => item.Code == value)?.Name;
        }

        /// <summary>按进出方向取名称（大华 <c>emEventType</c>：0 未知 / 1 进 / 2 出）</summary>
        public static string? DescribeDirection(int direction)
            => Directions.FirstOrDefault(item => item.Code == direction)?.Name;

        /// <summary>按事件主类型取名称（1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件）</summary>
        public static string? DescribeMajor(int major)
            => Majors.FirstOrDefault(item => item.Code == major)?.Name;

        /// <summary>生成对外字典（业务码 + 大华枚举码表，便于一次拉取）</summary>
        public static object Snapshot() => new
        {
            eventTypes = EventTypes,
            directions = Directions,
            majors = Majors,
            openMethods = AccessControlOpenMethods.Snapshot(),
            errorCodes = AccessControlErrorCodes.Snapshot(),
        };
    }
}
