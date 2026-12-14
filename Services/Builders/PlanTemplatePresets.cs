using DahuaMachineDocking.WebApi.Dtos;

namespace DahuaMachineDocking.WebApi.Services.Builders
{
    /// <summary>
    /// 计划模板预置：工作日 / 全天通行 / 节假日。
    ///
    /// <para>
    /// 只负责"构造请求体"，下发仍走既有 <c>SetWeekScheduleRequest</c> / <c>SetHolidayRequest</c> 与
    /// <c>WeekScheduleSet</c> / <c>HolidaySet</c> 任务，设备侧报文格式不变。
    /// </para>
    /// <para>
    /// 注意：模板是<b>整体覆盖</b>（设备要求同一天的多时段放在同一个 Sections 里），
    /// 套用前请确认该计划下标（Index）当前没有被其他业务使用。
    /// </para>
    /// </summary>
    public static class PlanTemplatePresets
    {
        /// <summary>工作日：周一~周五 08:00-12:00、13:00-18:00；周六日无时段。</summary>
        public const string Workday = "workday";

        /// <summary>全天通行：每天 00:00:00-23:59:59。</summary>
        public const string AlwaysOpen = "always-open";

        /// <summary>节假日：按传入日期建一个假日组 + 全天通行计划。</summary>
        public const string Holiday = "holiday";

        /// <summary>构造"工作日"周计划模板。</summary>
        public static SetWeekScheduleRequest BuildWorkday(string deviceSn, int index)
            => new()
            {
                DeviceSn = deviceSn,
                Index = index,
                Name = "工作日",
                Enable = true,
                Days = new List<WeekDayScheduleModel>
                {
                    Day(1, ("08:00:00", "12:00:00"), ("13:00:00", "18:00:00")), // 周一
                    Day(2, ("08:00:00", "12:00:00"), ("13:00:00", "18:00:00")),
                    Day(3, ("08:00:00", "12:00:00"), ("13:00:00", "18:00:00")),
                    Day(4, ("08:00:00", "12:00:00"), ("13:00:00", "18:00:00")),
                    Day(5, ("08:00:00", "12:00:00"), ("13:00:00", "18:00:00")), // 周五
                    Day(6),                                                     // 周六：无时段
                    Day(0),                                                     // 周日：无时段
                },
            };

        /// <summary>构造"全天通行"周计划模板。</summary>
        public static SetWeekScheduleRequest BuildAlwaysOpen(string deviceSn, int index)
            => new()
            {
                DeviceSn = deviceSn,
                Index = index,
                Name = "全天通行",
                Enable = true,
                Days = new List<WeekDayScheduleModel>
                {
                    Day(1, ("00:00:00", "23:59:59")),
                    Day(2, ("00:00:00", "23:59:59")),
                    Day(3, ("00:00:00", "23:59:59")),
                    Day(4, ("00:00:00", "23:59:59")),
                    Day(5, ("00:00:00", "23:59:59")),
                    Day(6, ("00:00:00", "23:59:59")),
                    Day(0, ("00:00:00", "23:59:59")), // 0 = 周日
                },
            };

        /// <summary>构造"节假日"假日组 + 假日计划模板（按传入日期）。</summary>
        public static SetHolidayRequest BuildHoliday(
            string deviceSn,
            int groupIndex,
            int planIndex,
            string? name,
            DateTime start,
            DateTime end,
            List<int>? doors)
            => new()
            {
                DeviceSn = deviceSn,
                GroupIndex = groupIndex,
                PlanIndex = planIndex,
                GroupEnable = true,
                GroupName = string.IsNullOrWhiteSpace(name) ? "节假日" : name!.Trim(),
                Days = new List<HolidayDayModel>
                {
                    new()
                    {
                        DayName = string.IsNullOrWhiteSpace(name) ? "节假日" : name!.Trim(),
                        StartTime = start.Date,
                        EndTime = end.Date.AddDays(1).AddSeconds(-1),
                    },
                },
                PlanEnable = true,
                PlanName = string.IsNullOrWhiteSpace(name) ? "节假日全天通行" : $"{name.Trim()}全天通行",
                RefGroupIndex = groupIndex,
                Sections = new List<TimeSegmentModel>
                {
                    new() { Enabled = true, Begin = "00:00:00", End = "23:59:59" },
                },
                Doors = doors is { Count: > 0 } ? doors : null,
            };

        private static WeekDayScheduleModel Day(int week, params (string Begin, string End)[] sections)
            => new()
            {
                Week = week,
                Sections = sections
                    .Select(section => new TimeSegmentModel
                    {
                        Enabled = true,
                        Begin = section.Begin,
                        End = section.End,
                    })
                    .ToList(),
            };
    }
}
