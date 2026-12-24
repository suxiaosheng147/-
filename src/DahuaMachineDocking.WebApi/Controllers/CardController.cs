using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 卡接口（消息任务模式 + 同步查看）。入参必须携带设备标识 DeviceSn；下发接口立即返回 <c>taskId</c>。
    /// </summary>
    [Tags("卡下发")]
    [Route("api/access-control/cards")]
    public sealed class CardController : DeviceApiControllerBase
    {
        private readonly DeviceOpsOptions _deviceOpsOptions;
        private readonly IDeviceOperations _operations;

        public CardController(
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

        /// <summary>下发卡：把卡号绑定到指定人员，异步执行。</summary>
        [HttpPost("issue")]
        public async Task<ApiResponse<EnqueueTaskResult>> Issue(
            [FromBody] IssueCardRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.CardIssue, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "卡下发任务已受理");
        }

        /// <summary>批量下发卡（异步任务）：入队后返回 taskId，逐条结果见任务详情。</summary>
        [HttpPost("batch")]
        public async Task<ApiResponse<EnqueueTaskResult>> IssueBatch(
            [FromBody] CardBatchIssueRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);
            ResolvePrefix(request.PersonType);
            EnsureBatchSize(request.Items.Count, _deviceOpsOptions.MaxBatchSize);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.CardBatch, request.DeviceSn, request, cancellationToken);
            return Accepted(task, $"卡批量下发任务已受理（{request.Items.Count} 条）");
        }

        /// <summary>删除卡，异步执行。</summary>
        [HttpPost("delete")]
        public async Task<ApiResponse<EnqueueTaskResult>> Delete(
            [FromBody] DeleteCardRequest request,
            CancellationToken cancellationToken)
        {
            ResolveDevice(request.DeviceSn);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.CardDelete, request.DeviceSn, request, cancellationToken);
            return Accepted(task, "卡删除任务已受理");
        }

        /// <summary>查看设备上的单张卡（同步返回，不入任务队列）。</summary>
        [HttpPost("get")]
        public async Task<ApiResponse<CardInfoModel>> Get([FromBody] QueryCardRequest request, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);

            var result = await _operations.QueryCardAsync(machine, request.CardId, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "查询失败", StatusCodes.Status502BadGateway);
            }

            var card = result.Data;

            return card.Exists
                ? ApiResponse<CardInfoModel>.Ok(card, "查询成功")
                : throw new DahuaApiException(card.Error ?? "设备上不存在该卡", StatusCodes.Status404NotFound);
        }

        /// <summary>查看设备上已有的全部卡。</summary>
        [HttpPost("list")]
        public async Task<ApiResponse<CardListResult>> List([FromBody] DeviceQueryRequest request, CancellationToken cancellationToken)
        {
            var machine = ResolveDevice(request.DeviceSn);

            var result = await _operations.QueryCardListAsync(machine, request.Take, cancellationToken);

            if (!result.Success)
            {
                throw new DahuaApiException(result.Message ?? "查询失败", StatusCodes.Status502BadGateway);
            }

            var cards = result.Data;

            return ApiResponse<CardListResult>.Ok(new CardListResult
            {
                DeviceSn = machine.MachineSN,
                Count = cards.Count,
                Items = cards
            }, $"设备上有 {cards.Count} 张卡");
        }
    }
}
