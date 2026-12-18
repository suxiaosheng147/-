using System.ComponentModel.DataAnnotations;

namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 时间计划相关接口（周计划 / 假日组 + 假日计划）的请求与响应模型。
    /// 字段布局对应设备侧 SDK 结构：
    /// 周计划     → NET_CFG_ACCESS_TIMESCHEDULE_INFO（配置命令 AccessTimeSchedule）
    /// 假日组     → NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO（EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP）
    /// 假日计划   → NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO（EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE）
    /// </summary>
    public static class ScheduleLimits
    {
        /// <summary>周计划里一周的天数（设备按 周日、周一 … 周六 排列）</summary>
        public const int WeekDayCount = 7;

        /// <summary>每天最多可配置的时段数</summary>
        public const int MaxSectionsPerDay = 4;

        /// <summary>周计划结构体 stuTimeEx 的时段数量（每天最多 6 段 × 7 天）</summary>
        public const int MaxSectionsPerDayEx = 6;

        /// <summary>一个假日组最多可配置的假日天数</summary>
        public const int MaxHolidayDaysPerGroup = 16;

        /// <summary>一个假日计划最多可配置的时段数</summary>
        public const int MaxSectionsPerPlan = 6;

        /// <summary>一个假日计划最多可生效的门数量</summary>
        public const int MaxDoorsPerPlan = 64;

        /// <summary>周计划 / 假日组 / 假日计划的下标上限（设备侧配置下标）</summary>
        public const int MaxIndex = 127;
    }

    /// <summary>
    /// 一个时间段（HH:mm:ss）。Begin == End 或 <see cref="Enabled"/> 为 false 表示该时段未启用。
    /// </summary>
    public class TimeSegmentModel
    {
        /// <summary>
        /// 该时段是否启用（false 时下发为不生效时段）
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// 开始时间，格式 HH:mm:ss
        /// </summary>
        public string Begin { get; set; } = "00:00:00";

        /// <summary>
        /// 结束时间，格式 HH:mm:ss
        /// </summary>
        public string End { get; set; } = "00:00:00";
    }

    /// <summary>
    /// 周计划中某一天的时间段（每一天最多 4 段）
    /// </summary>
    public class WeekDayScheduleModel
    {
        /// <summary>
        /// 星期：0=周日，1=周一，2=周二，3=周三，4=周四，5=周五，6=周六（与设备 stuTime 下标一致）
        /// </summary>
        [Range(0, 6, ErrorMessage = "星期 Week 取值范围 0-6（0=周日）")]
        public int Week { get; set; }

        /// <summary>
        /// 该天的时间段（最多 4 段）
        /// </summary>
        public List<TimeSegmentModel> Sections { get; set; } = new();
    }

    /// <summary>
    /// 周计划配置（对应设备一个门禁时间计划模板）
    /// </summary>
    public class WeekScheduleModel
    {
        /// <summary>
        /// 设备标识
        /// </summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 计划索引（设备上的配置下标，0 表示第 1 个计划模板）
        /// </summary>
        public int Index { get; set; }

        /// <summary>
        /// 计划是否启用
        /// </summary>
        public bool Enable { get; set; }

        /// <summary>
        /// 计划名称
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 一周的时间段（固定返回 7 天，按 周日 → 周六 排列）
        /// </summary>
        public List<WeekDayScheduleModel> Days { get; set; } = new();
    }

    /// <summary>
    /// 设置周计划。
    /// 未指定的字段（Name/Enable/Days 为 null）保留设备上的现值，只覆盖显式传入的部分。
    /// </summary>
    public class SetWeekScheduleRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 计划索引（设备上的配置下标，0 表示第 1 个计划模板）
        /// </summary>
        [Range(0, ScheduleLimits.MaxIndex, ErrorMessage = "计划索引 Index 取值范围 0-127")]
        public int Index { get; set; }

        /// <summary>
        /// 计划名称（可选：为 null 保留现值）
        /// </summary>
        public string? Name { get; set; }

        /// <summary>
        /// 是否启用（可选：为 null 保留现值）
        /// </summary>
        public bool? Enable { get; set; }

        /// <summary>
        /// 需要覆盖的星期时间段（可选：为 null 保留现值）。
        /// 只需传要修改的星期，未出现的星期保持设备现值。
        /// </summary>
        public List<WeekDayScheduleModel>? Days { get; set; }
    }

    /// <summary>
    /// 假日组里的一天
    /// </summary>
    public class HolidayDayModel
    {
        /// <summary>
        /// 假日名称（最长 32 字节）
        /// </summary>
        public string DayName { get; set; } = string.Empty;

        /// <summary>
        /// 假日开始时间（含年月日时分秒，结束时间必须不早于开始时间）
        /// </summary>
        public DateTime StartTime { get; set; }

        /// <summary>
        /// 假日结束时间
        /// </summary>
        public DateTime EndTime { get; set; }
    }

    /// <summary>
    /// 假日组（一组假日名称 + 起止时间，最多 16 天）
    /// </summary>
    public class HolidayGroupModel
    {
        /// <summary>
        /// 假日组是否启用
        /// </summary>
        public bool Enable { get; set; }

        /// <summary>
        /// 假日组名称（最长 32 字节）
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 假日明细
        /// </summary>
        public List<HolidayDayModel> Days { get; set; } = new();
    }

    /// <summary>
    /// 假日计划（引用一个假日组，配置该假日的通行时段与生效门）
    /// </summary>
    public class HolidayPlanModel
    {
        /// <summary>
        /// 假日计划是否启用
        /// </summary>
        public bool Enable { get; set; }

        /// <summary>
        /// 假日计划名称（最长 64 字节）
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 引用的假日组下标
        /// </summary>
        public int GroupIndex { get; set; }

        /// <summary>
        /// 通行时间段（最多 6 段）
        /// </summary>
        public List<TimeSegmentModel> Sections { get; set; } = new();

        /// <summary>
        /// 生效的门通道号（最多 64 个）
        /// </summary>
        public List<int> Doors { get; set; } = new();
    }

    /// <summary>
    /// 假日组 + 假日计划配置（合并读取结果）
    /// </summary>
    public class HolidayConfigModel
    {
        /// <summary>
        /// 设备标识
        /// </summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 假日组下标
        /// </summary>
        public int GroupIndex { get; set; }

        /// <summary>
        /// 假日计划下标
        /// </summary>
        public int PlanIndex { get; set; }

        /// <summary>
        /// 假日组
        /// </summary>
        public HolidayGroupModel Group { get; set; } = new();

        /// <summary>
        /// 假日计划
        /// </summary>
        public HolidayPlanModel Plan { get; set; } = new();
    }

    /// <summary>
    /// 设置假日组 + 假日计划（一次请求同时下发假日组与其引用的假日计划）。
    /// 未指定的字段（为 null）保留设备上的现值，只覆盖显式传入的部分。
    /// </summary>
    public class SetHolidayRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 假日组下标（0-127）
        /// </summary>
        [Range(0, ScheduleLimits.MaxIndex, ErrorMessage = "假日组下标 GroupIndex 取值范围 0-127")]
        public int GroupIndex { get; set; }

        /// <summary>
        /// 假日计划下标（0-127）
        /// </summary>
        [Range(0, ScheduleLimits.MaxIndex, ErrorMessage = "假日计划下标 PlanIndex 取值范围 0-127")]
        public int PlanIndex { get; set; }

        /// <summary>
        /// 假日组是否启用（可选：为 null 保留现值）
        /// </summary>
        public bool? GroupEnable { get; set; }

        /// <summary>
        /// 假日组名称（可选：为 null 保留现值）
        /// </summary>
        public string? GroupName { get; set; }

        /// <summary>
        /// 假日明细（可选：为 null 保留现值；传空数组表示清空该假日组）
        /// </summary>
        public List<HolidayDayModel>? Days { get; set; }

        /// <summary>
        /// 假日计划是否启用（可选：为 null 保留现值）
        /// </summary>
        public bool? PlanEnable { get; set; }

        /// <summary>
        /// 假日计划名称（可选：为 null 保留现值）
        /// </summary>
        public string? PlanName { get; set; }

        /// <summary>
        /// 假日计划引用的假日组下标（可选：为 null 时默认引用本次请求的 <see cref="GroupIndex"/>）
        /// </summary>
        public int? RefGroupIndex { get; set; }

        /// <summary>
        /// 假日计划的通行时间段（可选：为 null 保留现值；最多 6 段）
        /// </summary>
        public List<TimeSegmentModel>? Sections { get; set; }

        /// <summary>
        /// 假日计划生效的门通道号（可选：为 null 保留现值；传空数组表示不限制）
        /// </summary>
        public List<int>? Doors { get; set; }
    }
}
