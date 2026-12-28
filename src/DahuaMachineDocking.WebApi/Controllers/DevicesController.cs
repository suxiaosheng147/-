using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 设备管理接口：在线设备列表 / 详情、SDK 状态、重启监听、手动同步、强制下线。
    ///
    /// <para>
    /// 设备通过 SDK 主动注册上线后进入设备池（掉线即移出），因此"列表"即"当前在线设备"。
    /// 下发类接口仍走 <c>/api/{person|card|face|...}</c>，这里只管设备与会话。
    /// </para>
    /// </summary>
    [ApiController]
    [Route("api/devices")]
    [Tags("设备管理")]
    [Produces("application/json")]
    public sealed class DevicesController : ControllerBase
    {
        private readonly DeviceManager _devices;
        private readonly DahuaSdkService _sdk;
        private readonly IPlatformDeviceSyncJob _syncJob;
        private readonly DeviceTaskQueue _tasks;

        public DevicesController(
            DeviceManager devices,
            DahuaSdkService sdk,
            IPlatformDeviceSyncJob syncJob,
            DeviceTaskQueue tasks)
        {
            _devices = devices;
            _sdk = sdk;
            _syncJob = syncJob;
            _tasks = tasks;
        }

        /// <summary>在线设备列表。</summary>
        [HttpGet]
        public ApiResponse<DeviceListModel> List([FromQuery] bool onlineOnly = true)
        {
            var result = new DeviceListModel
            {
                Items = _devices.Snapshot()
                    .Where(machine => !onlineOnly || _devices.IsOnline(machine.MachineSN))
                    .Select(ToItem)
                    .ToList(),
            };

            result.Count = result.Items.Count;

            return ApiResponse<DeviceListModel>.Ok(result, $"在线设备 {result.Count} 台");
        }

        /// <summary>查询单个设备（不在设备池中时返回 404）。</summary>
        [HttpGet("{deviceSn}")]
        public ActionResult<ApiResponse<DeviceItemModel>> Get(string deviceSn)
        {
            if (!_devices.TryGet(deviceSn, out var machine))
            {
                return NotFound(ApiResponse<DeviceItemModel>.Fail(
                    StatusCodes.Status404NotFound,
                    $"设备未注册或已下线：{deviceSn}"));
            }

            return Ok(ApiResponse<DeviceItemModel>.Ok(ToItem(machine)));
        }

        /// <summary>SDK 运行状态（初始化、监听句柄、在线设备）。</summary>
        [HttpGet("sdk")]
        public ApiResponse<SdkStatusModel> SdkStatus()
            => ApiResponse<SdkStatusModel>.Ok(CreateSdkStatus());

        /// <summary>重启设备注册监听（排障用：端口被旧进程占用后无需重启服务）。</summary>
        [HttpPost("listen")]
        public ApiResponse<SdkStatusModel> RestartListen()
        {
            var ok = _sdk.RestartListen();

            LogHelper.Info($"手动重启设备注册监听：{(ok ? "成功" : "失败")}（{_sdk.ListenAddress}:{_sdk.ListenPort}）");

            return ok
                ? ApiResponse<SdkStatusModel>.Ok(CreateSdkStatus(), "监听已重启")
                : throw new DahuaApiException(
                    $"设备注册监听重启失败（{_sdk.ListenAddress}:{_sdk.ListenPort}），请检查端口占用与 ServerAddress 配置",
                    StatusCodes.Status502BadGateway,
                    502);
        }

        /// <summary>设备全量初始化（清空人员/卡/人脸，重新下发管理员与门禁模板），异步执行。</summary>
        [HttpPost("{deviceSn}/init")]
        public async Task<ApiResponse<EnqueueTaskResult>> Init(
            string deviceSn,
            CancellationToken cancellationToken)
        {
            if (!_devices.EnsureOnline(deviceSn, out _, out var reason))
            {
                throw new DahuaApiException(reason, StatusCodes.Status400BadRequest);
            }

            var request = new DeviceInitRequest { DeviceSn = deviceSn };
            var task = await _tasks.EnqueueAsync(DeviceTaskType.DeviceInit, deviceSn, request, cancellationToken);

            return ApiResponse<EnqueueTaskResult>.Ok(new EnqueueTaskResult
            {
                TaskId = task.TaskId,
                DeviceSn = task.DeviceSn,
                TaskType = task.TaskType,
                Status = task.Status,
                DetailUrl = $"/api/tasks/{task.TaskId}",
            }, "设备初始化任务已受理");
        }

        /// <summary>手动触发一次该设备的信息同步（等价于 Customize 定时任务的一轮）。</summary>
        [HttpPost("{deviceSn}/sync")]
        public async Task<ActionResult<ApiResponse<TaskResultData>>> Sync(
            string deviceSn,
            CancellationToken cancellationToken)
        {
            if (!_devices.EnsureOnline(deviceSn, out var machine, out var reason))
            {
                return BadRequest(ApiResponse<TaskResultData>.Fail(StatusCodes.Status400BadRequest, reason));
            }

            await _syncJob.SyncDeviceAsync(machine, cancellationToken);

            return Ok(ApiResponse<TaskResultData>.Ok(
                new TaskResultData { DeviceSn = machine.MachineSN },
                "同步已执行"));
        }

        /// <summary>强制设备下线并释放 SDK 资源。</summary>
        [HttpDelete("{deviceSn}/session")]
        public ActionResult<ApiResponse<object?>> ForceLogout(string deviceSn)
        {
            var removed = _sdk.RemoveDevice(deviceSn);

            if (!removed)
            {
                return NotFound(ApiResponse<object?>.Fail(
                    StatusCodes.Status404NotFound,
                    $"设备未在线或未注册：{deviceSn}"));
            }

            return Ok(ApiResponse<object?>.Ok(null, $"设备已下线：{deviceSn}"));
        }

        private SdkStatusModel CreateSdkStatus()
        {
            var online = _devices.OnlineDeviceSns().ToList();

            return new SdkStatusModel
            {
                Initialized = _sdk.IsSdkInitialized,
                ListenHandle = _sdk.ListenHandle.ToInt64(),
                ListenAddress = _sdk.ListenAddress,
                ListenPort = _sdk.ListenPort,
                OnlineDevices = online.Count,
                Devices = online,
                UptimeSeconds = RuntimeInfo.UptimeSeconds,
            };
        }

        private DeviceItemModel ToItem(DeviceConnection machine) => new()
        {
            DeviceSn = machine.MachineSN,
            Ip = machine.Ip,
            Port = machine.Port,
            Online = _devices.IsOnline(machine.MachineSN),
            LinkTime = machine.LinkTime,
            AdminId = machine.adminId,
            AdminName = machine.adminName,
            EventSubscription = _sdk.GetEventSubscriptionStatus(machine.MachineSN),
        };
    }
}
