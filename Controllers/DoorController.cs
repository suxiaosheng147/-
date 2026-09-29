using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 门禁接口。下发类（settime）为消息任务模式并必须携带设备标识 DeviceSn；查询类（config）同步返回。
    /// 统一返回 OutputModel&lt;T&gt;。
    /// </summary>
    [Tags("门禁下发")]
    public class DoorController : DeviceApiControllerBase
    {
        public DoorController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
            : base(devices, settings, tasks) { }

        /// <summary>
        /// 设置门禁时间段/计划模板（支持单组时间段与周计划/假日组），异步执行
        /// </summary>
        [HttpPost("settime")]
        public async Task<OutputModel<EnqueueTaskResult>> SetTime([FromBody] SetDoorTimeRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.DoorSetTime, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "门禁时段设置任务已受理");
        }

        /// <summary>
        /// 读取门禁配置（必须携带设备标识 deviceSn）
        /// </summary>
        [HttpGet("config")]
        public OutputModel<DeviceInfoModel> Config([FromQuery] string deviceSn)
        {
            if (!TryResolveDevice(deviceSn, out var machine, out var error))
                return OutputModel.Fail<DeviceInfoModel>(error!);

            bool success = SetDoor.GetConfig(machine.lLoginID);
            if (!success)
                return OutputModel.Fail<DeviceInfoModel>("门禁配置读取失败");

            var info = new DeviceInfoModel
            {
                DeviceSn = machine.MachineSN,
                Ip = machine.Ip,
                Port = machine.Port,
                Online = true,
                LinkTime = machine.LinkTime,
                AdminId = machine.adminId,
                AdminName = machine.adminName
            };

            return OutputModel.Ok(info, "门禁配置读取成功");
        }
    }
}
