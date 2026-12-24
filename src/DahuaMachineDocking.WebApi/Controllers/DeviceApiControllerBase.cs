using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 设备类接口基类：统一「设备标识必填 + 设备在线」校验、任务受理凭据与错误语义。
    ///
    /// <para>
    /// 契约（E 批次）：统一返回 <see cref="ApiResponse{T}"/>；参数/前置条件不满足抛
    /// <see cref="DahuaApiException"/>（HTTP 400），由 <c>ApiExceptionMiddleware</c> 统一输出。
    /// <b>请求体字段与设备侧参数保持不变</b>。
    /// </para>
    /// </summary>
    [ApiController]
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

        /// <summary>按设备标识解析在线设备；失败抛 400。</summary>
        protected DeviceConnection ResolveDevice(string? deviceSn)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
            {
                throw new DahuaApiException("设备标识 DeviceSn 必填", StatusCodes.Status400BadRequest);
            }

            if (!Devices.EnsureOnline(deviceSn, out var machine, out var reason))
            {
                throw new DahuaApiException(reason, StatusCodes.Status400BadRequest);
            }

            return machine;
        }

        /// <summary>校验人员类型并转成设备侧前缀；失败抛 400。</summary>
        protected static string ResolvePrefix(string? personType)
        {
            try
            {
                return PersonTypes.ToDevicePrefix(personType);
            }
            catch (ArgumentException ex)
            {
                throw new DahuaApiException(ex.Message, StatusCodes.Status400BadRequest);
            }
        }

        /// <summary>构造任务受理凭据。</summary>
        protected static EnqueueTaskResult Receipt(DeviceTask task) => new()
        {
            TaskId = task.TaskId,
            DeviceSn = task.DeviceSn,
            TaskType = task.TaskType,
            Status = task.Status,
            DetailUrl = $"/api/tasks/{task.TaskId}"
        };

        /// <summary>任务受理结果（下发接口使用）。</summary>
        protected static ApiResponse<EnqueueTaskResult> Accepted(DeviceTask task, string message = "任务已受理")
            => ApiResponse<EnqueueTaskResult>.Ok(Receipt(task), message);

        /// <summary>批量明细条数校验（上限取 <c>Dahua:DeviceOps:MaxBatchSize</c>，0 = 不限）。</summary>
        protected static void EnsureBatchSize(int count, int max)
        {
            if (count <= 0)
            {
                throw new DahuaApiException("批量明细 Items 至少 1 条", StatusCodes.Status400BadRequest);
            }

            if (max > 0 && count > max)
            {
                throw new DahuaApiException(
                    $"单次批量最多 {max} 条，收到 {count} 条（可调大 Dahua:DeviceOps:MaxBatchSize）",
                    StatusCodes.Status400BadRequest);
            }
        }
    }
}
