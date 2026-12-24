using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.Builders;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 时间计划接口：周计划（门禁时间计划模板）与假日组 + 假日计划。
    ///
    /// <para>
    /// 查询类（GET）同步返回设备当前配置；设置类（POST）为消息任务模式，入队后返回 <c>taskId</c>。
    /// 请求体沿用原有 DTO（字段不变）。
    /// </para>
    /// </summary>
    [Tags("时间计划")]
    [Route("api/access-control/plan-templates")]
    public sealed class ScheduleController : DeviceApiControllerBase
    {
        private readonly IDeviceOperations _operations;

        public ScheduleController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks, IDeviceOperations operations)
            : base(devices, settings, tasks)
        {
            _operations = operations;
        }

        /// <summary>读取周计划（门禁时间计划模板）。</summary>
        /// <param name="deviceSn">设备标识（设备 SN / 平台机器编号）。</param>
        /// <param name="index">计划下标，0 表示第 1 个计划模板。</param>
        [HttpGet("week")]
        public async Task<ApiResponse<WeekScheduleModel>> GetWeek(
            [FromQuery] string deviceSn,
            [FromQuery] int index = 0,
            CancellationToken cancellationToken = default)
        {
            var machine = ResolveDevice(deviceSn);

            if (index < 0 || index > ScheduleLimits.MaxIndex)
            {
                throw new DahuaApiException($"计划索引 Index 取值范围 0-{ScheduleLimits.MaxIndex}", StatusCodes.Status400BadRequest);
            }

            var result = await _operations.GetWeekScheduleAsync(machine, index, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException($"周计划读取失败：{result.Message}", StatusCodes.Status502BadGateway);
            }

            return ApiResponse<WeekScheduleModel>.Ok(result.Data, "周计划读取成功");
        }

        /// <summary>
        /// 设置周计划（门禁时间计划模板），异步执行。
        /// 未指定的字段（Name/Enable/Days 为 null）保留设备现值；Days 中只覆盖传入的星期与时段。
        /// </summary>
        [HttpPost("week")]
        public async Task<ApiResponse<EnqueueTaskResult>> SetWeek(
            [FromBody] SetWeekScheduleRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);

            if (!ValidateWeekRequest(request, out var invalid))
            {
                throw new DahuaApiException(invalid, StatusCodes.Status400BadRequest);
            }

            var task = await Tasks.EnqueueAsync(DeviceTaskType.WeekScheduleSet, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "周计划设置任务已受理");
        }

        /// <summary>读取假日组 + 假日计划。</summary>
        [HttpGet("holiday")]
        public async Task<ApiResponse<HolidayConfigModel>> GetHoliday(
            [FromQuery] string deviceSn,
            [FromQuery] int groupIndex = 0,
            [FromQuery] int planIndex = 0,
            CancellationToken cancellationToken = default)
        {
            var machine = ResolveDevice(deviceSn);

            if (groupIndex < 0 || groupIndex > ScheduleLimits.MaxIndex)
            {
                throw new DahuaApiException($"假日组下标 GroupIndex 取值范围 0-{ScheduleLimits.MaxIndex}", StatusCodes.Status400BadRequest);
            }

            if (planIndex < 0 || planIndex > ScheduleLimits.MaxIndex)
            {
                throw new DahuaApiException($"假日计划下标 PlanIndex 取值范围 0-{ScheduleLimits.MaxIndex}", StatusCodes.Status400BadRequest);
            }

            var result = await _operations.GetHolidayAsync(machine, groupIndex, planIndex, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException($"假日配置读取失败：{result.Message}", StatusCodes.Status502BadGateway);
            }

            return ApiResponse<HolidayConfigModel>.Ok(result.Data, "假日组与假日计划读取成功");
        }

        /// <summary>
        /// 设置假日组 + 假日计划，异步执行。
        /// 一次请求同时下发假日组与其引用的假日计划；未指定的字段（为 null）保留设备现值。
        /// </summary>
        [HttpPost("holiday")]
        public async Task<ApiResponse<EnqueueTaskResult>> SetHoliday(
            [FromBody] SetHolidayRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);

            if (!ValidateHolidayRequest(request, out var invalid))
            {
                throw new DahuaApiException(invalid, StatusCodes.Status400BadRequest);
            }

            var task = await Tasks.EnqueueAsync(DeviceTaskType.HolidaySet, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "假日组与假日计划设置任务已受理");
        }

        /// <summary>
        /// 套用计划模板预置：
        /// <list type="bullet">
        /// <item><c>workday</c>：周一~周五 08:00-12:00 / 13:00-18:00；</item>
        /// <item><c>always-open</c>：每天 00:00:00-23:59:59；</item>
        /// <item><c>holiday</c>：按 <c>from</c>/<c>to</c> 建假日组 + 全天通行计划。</item>
        /// </list>
        /// 模板会整体覆盖指定下标的计划，请确认该下标未被其他业务占用。
        /// </summary>
        [HttpPost("presets/{preset}")]
        public async Task<ApiResponse<EnqueueTaskResult>> ApplyPreset(
            string preset,
            [FromQuery] string? deviceSn,
            [FromQuery] int index = 0,
            [FromQuery] int groupIndex = 0,
            [FromQuery] int planIndex = 0,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string? name = null,
            [FromQuery] int[]? doors = null,
            CancellationToken cancellationToken = default)
        {
            var machine = ResolveDevice(deviceSn);
            var key = (preset ?? string.Empty).Trim().ToLowerInvariant();

            if (key is PlanTemplatePresets.Workday or PlanTemplatePresets.AlwaysOpen)
            {
                if (index < 0 || index > ScheduleLimits.MaxIndex)
                {
                    throw new DahuaApiException($"计划索引 Index 取值范围 0-{ScheduleLimits.MaxIndex}", StatusCodes.Status400BadRequest);
                }

                var request = key == PlanTemplatePresets.Workday
                    ? PlanTemplatePresets.BuildWorkday(machine.MachineSN, index)
                    : PlanTemplatePresets.BuildAlwaysOpen(machine.MachineSN, index);

                var task = await Tasks.EnqueueAsync(DeviceTaskType.WeekScheduleSet, request.DeviceSn, request, cancellationToken);
                return Accepted(task, $"计划模板 {key} 已受理（下标 {index}）");
            }

            if (key == PlanTemplatePresets.Holiday)
            {
                if (!from.HasValue || !to.HasValue)
                {
                    throw new DahuaApiException("holiday 模板需要 from / to 日期", StatusCodes.Status400BadRequest);
                }

                if (to.Value <= from.Value)
                {
                    throw new DahuaApiException("结束日期必须大于开始日期", StatusCodes.Status400BadRequest);
                }

                var request = PlanTemplatePresets.BuildHoliday(
                    machine.MachineSN, groupIndex, planIndex, name, from.Value, to.Value, doors?.ToList());

                var task = await Tasks.EnqueueAsync(DeviceTaskType.HolidaySet, request.DeviceSn, request, cancellationToken);
                return Accepted(task, $"假日模板已受理（组 {groupIndex} / 计划 {planIndex}）");
            }

            throw new DahuaApiException(
                $"preset 取值：{PlanTemplatePresets.Workday} / {PlanTemplatePresets.AlwaysOpen} / {PlanTemplatePresets.Holiday}",
                StatusCodes.Status400BadRequest);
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
