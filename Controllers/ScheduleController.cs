using DaHuaMachineDocking.Distribute;
using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 时间计划接口：周计划（门禁时间计划模板）与假日组 + 假日计划。
    /// 查询类（week / holiday 的 GET）同步返回设备当前配置；
    /// 设置类（week / holiday 的 POST）为消息任务模式，必须携带设备标识 DeviceSn，入队后返回 TaskId。
    /// 统一返回 OutputModel&lt;T&gt;。
    /// </summary>
    [Tags("时间计划")]
    public class ScheduleController : DeviceApiControllerBase
    {
        public ScheduleController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
            : base(devices, settings, tasks) { }

        /// <summary>
        /// 读取周计划（门禁时间计划模板）
        /// </summary>
        /// <param name="deviceSn">设备标识（设备 SN / 平台机器编号）</param>
        /// <param name="index">计划下标，0 表示第 1 个计划模板</param>
        [HttpGet("week")]
        public OutputModel<WeekScheduleModel> GetWeek([FromQuery] string deviceSn, [FromQuery] int index = 0)
        {
            if (!TryResolveDevice(deviceSn, out var machine, out var error))
                return OutputModel.Fail<WeekScheduleModel>(error!);

            if (index < 0 || index > ScheduleLimits.MaxIndex)
                return OutputModel.Fail<WeekScheduleModel>($"计划索引 Index 取值范围 0-{ScheduleLimits.MaxIndex}");

            bool success = SetSchedule.GetWeekSchedule(machine.lLoginID, index, machine.MachineSN, out var model, out var reason);

            return success
                ? OutputModel.Ok(model, "周计划读取成功")
                : OutputModel.Fail<WeekScheduleModel>($"周计划读取失败：{reason}");
        }

        /// <summary>
        /// 设置周计划（门禁时间计划模板），异步执行。
        /// 未指定的字段（Name/Enable/Days 为 null）保留设备现值；Days 中只覆盖传入的星期与时段。
        /// </summary>
        [HttpPost("week")]
        public async Task<OutputModel<EnqueueTaskResult>> SetWeek([FromBody] SetWeekScheduleRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!ValidateWeekRequest(request, out var invalid))
                return OutputModel.Fail<EnqueueTaskResult>(invalid);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.WeekScheduleSet, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "周计划设置任务已受理");
        }

        /// <summary>
        /// 读取假日组 + 假日计划
        /// </summary>
        /// <param name="deviceSn">设备标识（设备 SN / 平台机器编号）</param>
        /// <param name="groupIndex">假日组下标</param>
        /// <param name="planIndex">假日计划下标</param>
        [HttpGet("holiday")]
        public OutputModel<HolidayConfigModel> GetHoliday(
            [FromQuery] string deviceSn,
            [FromQuery] int groupIndex = 0,
            [FromQuery] int planIndex = 0)
        {
            if (!TryResolveDevice(deviceSn, out var machine, out var error))
                return OutputModel.Fail<HolidayConfigModel>(error!);

            if (groupIndex < 0 || groupIndex > ScheduleLimits.MaxIndex)
                return OutputModel.Fail<HolidayConfigModel>($"假日组下标 GroupIndex 取值范围 0-{ScheduleLimits.MaxIndex}");

            if (planIndex < 0 || planIndex > ScheduleLimits.MaxIndex)
                return OutputModel.Fail<HolidayConfigModel>($"假日计划下标 PlanIndex 取值范围 0-{ScheduleLimits.MaxIndex}");

            bool success = DaHuaMachineDocking.Distribute.SetHoliday.GetHoliday(machine.lLoginID, groupIndex, planIndex, machine.MachineSN, out var model, out var reason);

            return success
                ? OutputModel.Ok(model, "假日组与假日计划读取成功")
                : OutputModel.Fail<HolidayConfigModel>($"假日配置读取失败：{reason}");
        }

        /// <summary>
        /// 设置假日组 + 假日计划，异步执行。
        /// 一次请求同时下发假日组与其引用的假日计划；未指定的字段（为 null）保留设备现值。
        /// </summary>
        [HttpPost("holiday")]
        public async Task<OutputModel<EnqueueTaskResult>> SetHoliday([FromBody] SetHolidayRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!ValidateHolidayRequest(request, out var invalid))
                return OutputModel.Fail<EnqueueTaskResult>(invalid);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.HolidaySet, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "假日组与假日计划设置任务已受理");
        }
        #region 入参校验

        private static bool ValidateWeekRequest(SetWeekScheduleRequest request, out string error)
        {
            error = string.Empty;

            if (request.Days == null)
                return true;

            if (request.Days.Count > ScheduleLimits.WeekDayCount)
            {
                error = $"周计划最多 {ScheduleLimits.WeekDayCount} 天，收到 {request.Days.Count} 天";
                return false;
            }

            var weeks = new HashSet<int>();

            foreach (var day in request.Days)
            {
                if (day == null)
                    continue;

                if (day.Week < 0 || day.Week >= ScheduleLimits.WeekDayCount)
                {
                    error = $"星期 Week 取值范围 0-{ScheduleLimits.WeekDayCount - 1}（0=周日），收到 {day.Week}";
                    return false;
                }

                if (!weeks.Add(day.Week))
                {
                    error = $"星期 {day.Week} 重复下发，请合并为一个对象";
                    return false;
                }

                if (day.Sections != null && day.Sections.Count > ScheduleLimits.MaxSectionsPerDay)
                {
                    error = $"星期 {day.Week} 最多 {ScheduleLimits.MaxSectionsPerDay} 个时间段，收到 {day.Sections.Count} 个";
                    return false;
                }
            }

            return true;
        }

        private static bool ValidateHolidayRequest(SetHolidayRequest request, out string error)
        {
            error = string.Empty;

            if (request.Days != null)
            {
                if (request.Days.Count > ScheduleLimits.MaxHolidayDaysPerGroup)
                {
                    error = $"假日组最多 {ScheduleLimits.MaxHolidayDaysPerGroup} 天，收到 {request.Days.Count} 天";
                    return false;
                }

                int index = 0;

                foreach (var day in request.Days)
                {
                    index++;

                    if (day == null)
                        continue;

                    if (day.EndTime < day.StartTime)
                    {
                        error = $"第 {index} 个假日结束时间早于开始时间";
                        return false;
                    }
                }
            }

            if (request.Sections != null && request.Sections.Count > ScheduleLimits.MaxSectionsPerPlan)
            {
                error = $"假日计划最多 {ScheduleLimits.MaxSectionsPerPlan} 个时间段，收到 {request.Sections.Count} 个";
                return false;
            }

            if (request.Doors != null && request.Doors.Count > ScheduleLimits.MaxDoorsPerPlan)
            {
                error = $"假日计划最多 {ScheduleLimits.MaxDoorsPerPlan} 个生效门，收到 {request.Doors.Count} 个";
                return false;
            }

            return true;
        }

        #endregion
    }
}
