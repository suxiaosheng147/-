using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 设备管理接口，统一返回 OutputModel&lt;T&gt;。
    /// 设备通过 SDK 主动注册上线后进入设备池；操作类接口必须携带设备标识 DeviceSn。
    /// </summary>
    [Tags("设备管理")]
    public class DeviceController : DeviceApiControllerBase
    {
        private readonly DahuaSdkService _sdkService;
        private readonly DeviceSyncJob _syncJob;

        public DeviceController(
            DeviceManager devices,
            Settings settings,
            DeviceTaskQueue tasks,
            DahuaSdkService sdkService,
            DeviceSyncJob syncJob) : base(devices, settings, tasks)
        {
            _sdkService = sdkService;
            _syncJob = syncJob;
        }

        /// <summary>
        /// 当前在线设备列表
        /// </summary>
        [HttpGet("list")]
        public OutputModel<DeviceListResult> List()
        {
            var result = new DeviceListResult
            {
                Items = Devices.Snapshot().Select(d => new DeviceInfoModel
                {
                    DeviceSn = d.MachineSN,
                    Ip = d.Ip,
                    Port = d.Port,
                    Online = d.lLoginID != IntPtr.Zero,
                    LinkTime = d.LinkTime,
                    AdminId = d.adminId,
                    AdminName = d.adminName
                }).ToList()
            };
            result.Count = result.Items.Count;

            return OutputModel.Ok(result, $"在线设备 {result.Count} 台");
        }

        /// <summary>
        /// 查询指定设备是否在线
        /// </summary>
        [HttpGet("{deviceSn}")]
        public OutputModel<DeviceInfoModel> Get(string deviceSn)
        {
            if (!TryResolveDevice(deviceSn, out var machine, out var error))
                return OutputModel.Fail<DeviceInfoModel>(error!);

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

            return OutputModel.Ok(info);
        }

        /// <summary>
        /// 设备全量初始化：清空人员/卡/人脸，重新下发管理员与门禁模板，异步执行
        /// </summary>
        [HttpPost("init")]
        public async Task<OutputModel<EnqueueTaskResult>> Init([FromBody] DeviceInitRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.DeviceInit, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "设备初始化任务已受理");
        }

        /// <summary>
        /// 手动触发一次该设备的信息同步（等价于 Customize 定时任务的一轮）
        /// </summary>
        [HttpPost("sync")]
        public async Task<OutputModel<TaskResultData>> Sync([FromBody] DeviceInitRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return OutputModel.Fail<TaskResultData>(error!);

            await _syncJob.SyncDeviceAsync(machine, cancellationToken);

            var result = new TaskResultData { DeviceSn = machine.MachineSN };
            return OutputModel.Ok(result, "同步已执行");
        }

        /// <summary>
        /// 主动注销设备（下线并清理资源）
        /// </summary>
        [HttpPost("logout")]
        public OutputModel<object?> Logout([FromBody] DeviceInitRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.DeviceSn))
                return OutputModel.Fail("设备标识 DeviceSn 必填");

            bool success = _sdkService.RemoveDevice(request.DeviceSn.Trim());

            return success
                ? OutputModel.Ok("设备已注销")
                : OutputModel.Fail($"设备未在线或未注册：{request.DeviceSn}");
        }
    }
}
