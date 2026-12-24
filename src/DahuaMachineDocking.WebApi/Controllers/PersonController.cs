using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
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
        private readonly IDeviceOperations _operations;

        public PersonController(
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
        public async Task<ApiResponse<PersonInfoModel>> Get([FromBody] QueryPersonRequest request, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);
            var prefix = ResolvePrefix(request.PersonType);

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var result = await _operations.QueryPersonAsync(machine, szUserId, request.PersonType, request.PersonId, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "查询失败", StatusCodes.Status502BadGateway);
            }

            var person = result.Data;

            return person.Exists
                ? ApiResponse<PersonInfoModel>.Ok(person, "查询成功")
                : throw new DahuaApiException(person.Error ?? "设备上不存在该人员", StatusCodes.Status404NotFound);
        }

        /// <summary>
        /// 查询设备上的人员列表（分页，同步返回）。
        ///
        /// <para>
        /// 不带过滤条件时走<b>设备侧真分页</b>（<c>DoFindUserInfo</c> 的 <c>nStartNo</c> 直接定位起始序号），
        /// 只取当前页，翻页深度不影响耗时；总数取设备返回的 <c>nTotalCount</c>。
        /// </para>
        /// <para>
        /// 带 <c>keyword</c> / <c>employeeNos</c> / <c>personType</c> 时按 <c>maxScanCount</c> 扫描后内存过滤
        /// （大华 SDK 的人员查找不支持按姓名/类型做设备侧条件），命中数受扫描上限约束，
        /// 是否被截断看返回值里的 <c>truncated</c>。
        /// </para>
        /// </summary>
        /// <param name="request">查询条件（设备标识 DeviceSn 必填，其余可选）</param>
        [HttpPost("search")]
        public async Task<ApiResponse<PersonListResult>> SearchAsync([FromBody] QueryPersonListRequest request, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);

            var result = await _operations.QueryPersonPageAsync(machine, request, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "查询失败", StatusCodes.Status502BadGateway);
            }

            var data = result.Data;

            string message = data.Truncated
                ? $"查询成功，但设备人数超过扫描上限：本次只扫描了前 {request.MaxScanCount} 条"
                : $"查询成功，共 {data.Total} 条";

            return ApiResponse<PersonListResult>.Ok(data, message);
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
