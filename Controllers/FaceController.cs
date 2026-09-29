using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 人脸接口（消息任务模式 + 同步查看），统一返回 OutputModel&lt;T&gt;。
    /// 入参必须携带设备标识 DeviceSn；下发接口立即返回 TaskId。
    /// </summary>
    [Tags("人脸下发")]
    public class FaceController : DeviceApiControllerBase
    {
        public FaceController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
            : base(devices, settings, tasks) { }

        /// <summary>
        /// 下发人脸：下载照片并按 90KB 以内压缩后写入设备，异步执行
        /// </summary>
        [HttpPost("issue")]
        public async Task<OutputModel<EnqueueTaskResult>> Issue([FromBody] IssueFaceRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!TryResolvePrefix(request.PersonType, out _, out var prefixError))
                return OutputModel.Fail<EnqueueTaskResult>(prefixError!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.FaceIssue, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "人脸下发任务已受理");
        }

        /// <summary>
        /// 删除人脸，异步执行
        /// </summary>
        [HttpPost("delete")]
        public async Task<OutputModel<EnqueueTaskResult>> Delete([FromBody] DeleteFaceRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!TryResolvePrefix(request.PersonType, out _, out var prefixError))
                return OutputModel.Fail<EnqueueTaskResult>(prefixError!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.FaceDelete, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "人脸删除任务已受理");
        }

        /// <summary>
        /// 查看设备上该人员是否已下发人脸（同步返回，不入任务队列）
        /// </summary>
        [HttpPost("get")]
        public OutputModel<FaceInfoModel> Get([FromBody] QueryPersonRequest request)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return OutputModel.Fail<FaceInfoModel>(error!);

            if (!TryResolvePrefix(request.PersonType, out var prefix, out var prefixError))
                return OutputModel.Fail<FaceInfoModel>(prefixError!);

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var face = QueryAccessInfo.QueryFace(machine.lLoginID, szUserId, machine.MachineSN);

            return OutputModel.Ok(face, face.Exists ? "设备上已存在该人员的人脸" : "设备上不存在该人员的人脸");
        }

        /// <summary>
        /// 按工号（PersonId）从设备上取回该人员的人脸照片，同步返回 JPEG 图片。
        /// 成功时返回 image/jpeg 文件流；设备上无该人员人脸返回 404，参数/设备解析失败返回 400（均为 JSON）。
        /// </summary>
        [HttpPost("download")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/jpeg")]
        [ProducesResponseType(typeof(OutputModel<object?>), StatusCodes.Status400BadRequest, "application/json")]
        [ProducesResponseType(typeof(OutputModel<object?>), StatusCodes.Status404NotFound, "application/json")]
        public IActionResult Download([FromBody] QueryPersonRequest request)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return BadRequest(OutputModel.Fail<object?>(error!));

            if (!TryResolvePrefix(request.PersonType, out var prefix, out var prefixError))
                return BadRequest(OutputModel.Fail<object?>(prefixError!));

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var photo = QueryAccessInfo.QueryFacePhoto(machine.lLoginID, szUserId, machine.MachineSN, request.PersonType, request.PersonId);

            if (photo.Exists && photo.Photo.Length > 0)
                return File(photo.Photo, "image/jpeg", $"{szUserId}.jpg");

            var message = photo.Exists
                ? "设备回传的人脸照片为空"
                : $"设备上不存在工号 {request.PersonId} 的人脸照片";

            return NotFound(OutputModel.Fail<object?>(string.IsNullOrWhiteSpace(photo.Error) ? message : $"{message}（{photo.Error}）"));
        }
    }
}
