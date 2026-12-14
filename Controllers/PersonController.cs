using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 人员接口（消息任务模式 + 同步查看）。
    ///
    /// <para>
    /// 入参必须携带设备标识 DeviceSn；下发接口立即返回 <c>taskId</c>，
    /// 用 <c>GET /api/tasks/{taskId}</c> 查看执行详情。
    /// </para>
    /// </summary>
    [Tags("人员下发")]
    [Route("api/access-control/persons")]
    public sealed class PersonController : DeviceApiControllerBase
    {
        private readonly DeviceOpsOptions _deviceOpsOptions;

        public PersonController(
            DeviceManager devices,
            Settings settings,
            DeviceTaskQueue tasks,
            DeviceOpsOptions deviceOpsOptions)
            : base(devices, settings, tasks)
        {
            _deviceOpsOptions = deviceOpsOptions;
        }

        /// <summary>
        /// 下发人员基本信息（新增/修改），异步执行。
        /// 不含卡与人脸：卡走 <c>/api/access-control/cards/issue</c>，人脸走 <c>/api/access-control/faces/issue</c>。
        /// </summary>
        [HttpPost("issue")]
        public async Task<ApiResponse<EnqueueTaskResult>> Issue(
            [FromBody] IssuePersonRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonIssue, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "人员下发任务已受理");
        }

        /// <summary>删除人员（同时删除其人脸），异步执行。</summary>
        [HttpPost("delete")]
        public async Task<ApiResponse<EnqueueTaskResult>> Delete(
            [FromBody] DeletePersonRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonDelete, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "人员删除任务已受理");
        }

        /// <summary>查看设备上指定人员的详情（同步返回，不入任务队列）。</summary>
        [HttpPost("get")]
        public ApiResponse<PersonInfoModel> Get([FromBody] QueryPersonRequest request)
        {
            var machine = ResolveDevice(request.DeviceSn);
            var prefix = ResolvePrefix(request.PersonType);

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var person = QueryAccessInfo.QueryPerson(
                machine.lLoginID, szUserId, machine.MachineSN, request.PersonType, request.PersonId);

            return person.Exists
                ? ApiResponse<PersonInfoModel>.Ok(person, "查询成功")
                : throw new DahuaApiException(person.Error ?? "设备上不存在该人员", StatusCodes.Status404NotFound);
        }

        /// <summary>
        /// 批量下发人员（异步任务）：入队后返回 taskId，
        /// 用 <c>GET /api/tasks/{taskId}</c> 查看逐条结果（成功/失败明细）。
        /// </summary>
        [HttpPost("batch")]
        public async Task<ApiResponse<EnqueueTaskResult>> IssueBatch(
            [FromBody] PersonBatchIssueRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);
            EnsureBatchSize(request.Items.Count, _deviceOpsOptions.MaxBatchSize);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonBatch, request.DeviceSn, request, cancellationToken);
            return Accepted(task, $"人员批量下发任务已受理（{request.Items.Count} 条）");
        }

        /// <summary>
        /// 修改人员门权限（可通行的门、开门时段、假日计划、首卡权限），异步执行。
        /// </summary>
        [HttpPost("permission")]
        public async Task<ApiResponse<EnqueueTaskResult>> SetPermission(
            [FromBody] SetPersonPermissionRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonPermission, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "修改人员门权限任务已受理");
        }
    }
}
