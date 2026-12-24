using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 门禁接口：配置写入（异步任务）、配置读取、远程开门/关门、门状态。
    ///
    /// <para>
    /// 写入使用 <see cref="SetDoorTimeRequest"/>，路径为
    /// <c>PUT /api/access-control/doors/config</c>。
    /// </para>
    /// </summary>
    [Tags("门禁")]
    [Route("api/access-control/doors")]
    public sealed class DoorController : DeviceApiControllerBase
    {
        private readonly IDeviceOperations _operations;

        public DoorController(
            DeviceManager devices,
            Settings settings,
            DeviceTaskQueue tasks,
            IDeviceOperations operations)
            : base(devices, settings, tasks)
        {
            _operations = operations;
        }

        /// <summary>远程开门。</summary>
        [HttpPut("{doorNo:int}/open")]
        public async Task<ApiResponse<object>> Open(
            int doorNo,
            [FromQuery] string? deviceSn,
            CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(deviceSn);
            var result = await _operations.OpenDoorAsync(machine, doorNo, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(
                    result.Message ?? "开门失败",
                    result.Code == DeviceErrorCode.NotSupported
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status502BadGateway);
            }

            return ApiResponse<object>.Ok(new { deviceSn = machine.MachineSN, doorNo }, result.Message ?? "开门成功");
        }

        /// <summary>远程关门。</summary>
        [HttpPut("{doorNo:int}/close")]
        public async Task<ApiResponse<object>> Close(
            int doorNo,
            [FromQuery] string? deviceSn,
            CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(deviceSn);
            var result = await _operations.CloseDoorAsync(machine, doorNo, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(
                    result.Message ?? "关门失败",
                    result.Code == DeviceErrorCode.NotSupported
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status502BadGateway);
            }

            return ApiResponse<object>.Ok(new { deviceSn = machine.MachineSN, doorNo }, result.Message ?? "关门成功");
        }

        /// <summary>设置门禁运行状态：normal / alwaysOpen / alwaysClose（会改变现场门禁行为，请谨慎调用）。</summary>
        [HttpPut("{doorNo:int}/state")]
        public async Task<ApiResponse<object>> SetState(
            int doorNo,
            [FromQuery] string? deviceSn,
            [FromQuery] string? state,
            CancellationToken cancellationToken)
        {
            if (!Enum.TryParse<DoorRunningState>(state, ignoreCase: true, out var runningState))
            {
                throw new DahuaApiException(
                    "state 取值：normal / alwaysOpen / alwaysClose",
                    StatusCodes.Status400BadRequest);
            }

            var machine = ResolveDevice(deviceSn);
            var result = await _operations.SetDoorStateAsync(machine, doorNo, runningState, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(
                    result.Message ?? "门禁状态设置失败",
                    result.Code == DeviceErrorCode.NotSupported
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status502BadGateway);
            }

            return ApiResponse<object>.Ok(new
            {
                deviceSn = machine.MachineSN,
                doorNo,
                state = runningState.ToString(),
            }, result.Message ?? "设置成功");
        }

        /// <summary>查询门状态（OPEN / CLOSE / BREAK / UNKNOWN）。</summary>
        [HttpGet("{doorNo:int}/status")]
        public async Task<ApiResponse<object>> Status(
            int doorNo,
            [FromQuery] string? deviceSn,
            CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(deviceSn);
            var result = await _operations.GetDoorStatusAsync(machine, doorNo, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "门状态查询失败", StatusCodes.Status502BadGateway);
            }

            var status = result.Data ?? "UNKNOWN";
            var message = string.Equals(status, "UNKNOWN", StringComparison.OrdinalIgnoreCase)
                ? "设备返回 UNKNOWN（该型号可能不支持门状态查询）"
                : "门状态查询成功";

            return ApiResponse<object>.Ok(new
            {
                deviceSn = machine.MachineSN,
                doorNo,
                status,
            }, message);
        }

        /// <summary>设置门禁时间段/计划模板（支持单组时间段与周计划/假日组），异步执行。</summary>
        [HttpPut("config")]
        public async Task<ApiResponse<EnqueueTaskResult>> SetTime(
            [FromBody] SetDoorTimeRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.DoorSetTime, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "门禁时段设置任务已受理");
        }

        /// <summary>读取门禁配置（必须携带设备标识 deviceSn）。</summary>
        [HttpGet("config")]
        public async Task<ApiResponse<DeviceInfoModel>> Config([FromQuery] string? deviceSn, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(deviceSn);

            var result = await _operations.GetDoorConfigAsync(machine, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "门禁配置读取失败", StatusCodes.Status502BadGateway);
            }

            return ApiResponse<DeviceInfoModel>.Ok(new DeviceInfoModel
            {
                DeviceSn = machine.MachineSN,
                Ip = machine.Ip,
                Port = machine.Port,
                Online = true,
                LinkTime = machine.LinkTime,
                AdminId = machine.adminId,
                AdminName = machine.adminName
            }, "门禁配置读取成功");
        }
    }
}
