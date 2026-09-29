using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 人员接口（消息任务模式 + 同步查看），统一返回 OutputModel&lt;T&gt;。
    /// 入参必须携带设备标识 DeviceSn；下发接口立即返回 TaskId，用 /api/v1/task/{taskId} 查看执行详情。
    /// </summary>
    [Tags("人员下发")]
    public class PersonController : DeviceApiControllerBase
    {
        public PersonController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
            : base(devices, settings, tasks) { }

        /// <summary>
        /// 下发人员基本信息（新增/修改），异步执行。
        /// 不含卡与人脸：卡走 /api/v1/card/issue，人脸走 /api/v1/face/issue。
        /// </summary>
        [HttpPost("issue")]
        public async Task<OutputModel<EnqueueTaskResult>> Issue([FromBody] IssuePersonRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!TryResolvePrefix(request.PersonType, out _, out var prefixError))
                return OutputModel.Fail<EnqueueTaskResult>(prefixError!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonIssue, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "人员下发任务已受理");
        }

        /// <summary>
        /// 删除人员（同时删除其人脸），异步执行
        /// </summary>
        [HttpPost("delete")]
        public async Task<OutputModel<EnqueueTaskResult>> Delete([FromBody] DeletePersonRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!TryResolvePrefix(request.PersonType, out _, out var prefixError))
                return OutputModel.Fail<EnqueueTaskResult>(prefixError!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonDelete, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "人员删除任务已受理");
        }

        /// <summary>
        /// 查看设备上指定人员的详情（同步返回，不入任务队列）
        /// </summary>
        [HttpPost("get")]
        public OutputModel<PersonInfoModel> Get([FromBody] QueryPersonRequest request)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return OutputModel.Fail<PersonInfoModel>(error!);

            if (!TryResolvePrefix(request.PersonType, out var prefix, out var prefixError))
                return OutputModel.Fail<PersonInfoModel>(prefixError!);

            string szUserId = $"{prefix}{request.PersonId}-{machine.MachineSN}";
            var person = QueryAccessInfo.QueryPerson(
                machine.lLoginID, szUserId, machine.MachineSN, request.PersonType, request.PersonId);

            return person.Exists
                ? OutputModel.Ok(person, "查询成功")
                : OutputModel.Fail(person.Error ?? "设备上不存在该人员", OutputModel.ErrTypeShow, person);
        }

        /// <summary>
        /// 修改人员门权限（可通行的门、开门时段、假日计划、首卡权限），异步执行
        /// </summary>
        [HttpPost("permission")]
        public async Task<OutputModel<EnqueueTaskResult>> SetPermission([FromBody] SetPersonPermissionRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!TryResolvePrefix(request.PersonType, out _, out var prefixError))
                return OutputModel.Fail<EnqueueTaskResult>(prefixError!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.PersonPermission, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "修改人员门权限任务已受理");
        }
    }
}
