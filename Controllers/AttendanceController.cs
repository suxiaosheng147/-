using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 考勤（门禁记录）接口：从设备查询历史开门记录，只读不推送
    ///
    /// <para>
    /// 只读设备、不修改配置；查询区间由请求体给出（<see cref="QueryAttendanceRequest"/>）。
    /// 库内事件查询见 <c>GET /api/events</c>
    /// </para>
    /// </summary>
    [Tags("考勤记录")]
    [Route("api/access-control/events")]
    public sealed class AttendanceController : DeviceApiControllerBase
    {
        private readonly IDeviceOperations _operations;

        public AttendanceController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks, IDeviceOperations operations)
            : base(devices, settings, tasks)
        {
            _operations = operations;
        }

        /// <summary>查询指定设备的门禁（考勤）记录</summary>
        [HttpPost("search")]
        public async Task<ApiResponse<AttendanceQueryResult>> Query(
            [FromBody] QueryAttendanceRequest request,
            CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);

            if (request.EndTime <= request.StartTime)
            {
                throw new DahuaApiException("结束时间必须大于开始时间", StatusCodes.Status400BadRequest);
            }

            var result = await _operations.QueryDoorRecordsAsync(machine, request.StartTime, request.EndTime, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "门禁记录查询失败", StatusCodes.Status502BadGateway);
            }

            var records = result.Data ?? new List<Events>();

            return ApiResponse<AttendanceQueryResult>.Ok(new AttendanceQueryResult
            {
                DeviceSn = machine.MachineSN,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                Count = records.Count,
                Records = records
            }, $"查询到 {records.Count} 条记录");
        }
    }
}
