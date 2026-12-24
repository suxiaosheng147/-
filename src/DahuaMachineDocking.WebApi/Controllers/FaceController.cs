using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 人脸接口（消息任务模式 + 同步查看）。入参必须携带设备标识 DeviceSn；下发接口立即返回 <c>taskId</c>。
    /// </summary>
    [Tags("人脸下发")]
    [Route("api/access-control/faces")]
    public sealed class FaceController : DeviceApiControllerBase
    {
        private readonly DeviceOpsOptions _deviceOpsOptions;
        private readonly IDeviceOperations _operations;

        public FaceController(
            DeviceManager devices,
            Settings settings,
            DeviceTaskQueue tasks,
            DeviceOpsOptions deviceOpsOptions,
            IDeviceOperations operations)
            : base(devices, settings, tasks)
        {
            _deviceOpsOptions = deviceOpsOptions;
            _operations = operations;
        }

        /// <summary>下发人脸：下载照片并按 90KB 以内压缩后写入设备，异步执行。</summary>
        [HttpPost("issue")]
        public async Task<ApiResponse<EnqueueTaskResult>> Issue(
            [FromBody] IssueFaceRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.FaceIssue, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "人脸下发任务已受理");
        }

        /// <summary>批量下发人脸（异步任务）：每条都要下载并压缩照片，建议单批不超过 20 条。</summary>
        [HttpPost("batch")]
        public async Task<ApiResponse<EnqueueTaskResult>> IssueBatch(
            [FromBody] FaceBatchIssueRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);
            EnsureBatchSize(request.Items.Count, _deviceOpsOptions.MaxBatchSize);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.FaceBatch, request.DeviceSn, request, cancellationToken);
            return Accepted(task, $"人脸批量下发任务已受理（{request.Items.Count} 条）");
        }

        /// <summary>删除人脸，异步执行。</summary>
        [HttpPost("delete")]
        public async Task<ApiResponse<EnqueueTaskResult>> Delete(
            [FromBody] DeleteFaceRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.FaceDelete, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "人脸删除任务已受理");
        }

        /// <summary>查看设备上该人员是否已下发人脸（同步返回，不入任务队列）。</summary>
        [HttpPost("get")]
        public async Task<ApiResponse<FaceInfoModel>> Get([FromBody] QueryPersonRequest request, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);
            var prefix = ResolvePrefix(request.PersonType);

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var result = await _operations.QueryFaceAsync(machine, szUserId, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "查询失败", StatusCodes.Status502BadGateway);
            }

            var face = result.Data;

            return ApiResponse<FaceInfoModel>.Ok(
                face,
                face.Exists ? "设备上已存在该人员的人脸" : "设备上不存在该人员的人脸");
        }

        /// <summary>
        /// 按工号（PersonId）从设备上取回该人员的人脸照片，同步返回 JPEG 图片。
        /// 成功时返回 image/jpeg；设备上无该人员人脸返回 404，参数/设备解析失败返回 400（均为 JSON）。
        /// </summary>
        [HttpPost("download")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/jpeg")]
        [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest, "application/json")]
        [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound, "application/json")]
        public async Task<IActionResult> Download([FromBody] QueryPersonRequest request, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);
            var prefix = ResolvePrefix(request.PersonType);

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var result = await _operations.QueryFacePhotoAsync(machine, szUserId, request.PersonType, request.PersonId, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "查询失败", StatusCodes.Status502BadGateway);
            }

            var photo = result.Data;

            if (photo.Exists && photo.Photo.Length > 0)
            {
                return File(photo.Photo, "image/jpeg", $"{szUserId}.jpg");
            }

            var message = photo.Exists
                ? "设备回传的人脸照片为空"
                : $"设备上不存在工号 {request.PersonId} 的人脸照片";

            throw new DahuaApiException(
                string.IsNullOrWhiteSpace(photo.Error) ? message : $"{message}（{photo.Error}）",
                StatusCodes.Status404NotFound);
        }
    }
}
