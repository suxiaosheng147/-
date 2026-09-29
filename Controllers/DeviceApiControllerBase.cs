using DahuaMachineDocking.WebApi.Dtos;
using ISUPSDK.NETCore.Model;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 设备类接口基类：统一「设备标识 DeviceSn 必填 + 设备必须在线」的校验、任务入队与返回结构。
    /// 所有接口统一返回 OutputModel&lt;T&gt;，业务结果由 Status/ErrType/Message 表达。
    /// </summary>
    [ApiController]
    [Route("api/v1/[controller]")]
    [Produces("application/json")]
    public abstract class DeviceApiControllerBase : ControllerBase
    {
        protected readonly DeviceManager Devices;
        protected readonly Settings Settings;
        protected readonly DeviceTaskQueue Tasks;

        protected DeviceApiControllerBase(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
        {
            Devices = devices;
            Settings = settings;
            Tasks = tasks;
        }

        /// <summary>
        /// 按设备标识解析在线设备；失败时通过 <paramref name="error"/> 给出提示信息。
        /// </summary>
        protected bool TryResolveDevice(string? deviceSn, out im_machine machine, out string? error)
        {
            machine = null!;
            error = null;

            if (string.IsNullOrWhiteSpace(deviceSn))
            {
                error = "设备标识 DeviceSn 必填";
                return false;
            }

            if (!Devices.EnsureOnline(deviceSn, out machine, out var reason))
            {
                error = reason;
                return false;
            }

            return true;
        }

        /// <summary>
        /// 校验人员类型；失败时通过 <paramref name="error"/> 给出提示信息。
        /// </summary>
        protected bool TryResolvePrefix(string? personType, out string prefix, out string? error)
        {
            error = null;

            try
            {
                prefix = PersonTypes.ToDevicePrefix(personType);
                return true;
            }
            catch (ArgumentException ex)
            {
                prefix = string.Empty;
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 构造任务受理凭据
        /// </summary>
        protected static EnqueueTaskResult Receipt(DeviceTask task) => new()
        {
            TaskId = task.TaskId,
            DeviceSn = task.DeviceSn,
            TaskType = task.TaskType,
            Status = task.Status,
            DetailUrl = $"/api/v1/task/{task.TaskId}"
        };

        /// <summary>
        /// 统一的任务受理结果（下发接口使用）
        /// </summary>
        protected static OutputModel<EnqueueTaskResult> AcceptedTask(DeviceTask task, string message = "任务已受理")
            => OutputModel.Ok(Receipt(task), message);
    }
}
