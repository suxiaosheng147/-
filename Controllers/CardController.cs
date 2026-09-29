using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 卡接口（消息任务模式 + 同步查看），统一返回 OutputModel&lt;T&gt;。
    /// 入参必须携带设备标识 DeviceSn；下发接口立即返回 TaskId。
    /// </summary>
    [Tags("卡下发")]
    public class CardController : DeviceApiControllerBase
    {
        public CardController(DeviceManager devices, Settings settings, DeviceTaskQueue tasks)
            : base(devices, settings, tasks) { }

        /// <summary>
        /// 下发卡：把卡号绑定到指定人员，异步执行
        /// </summary>
        [HttpPost("issue")]
        public async Task<OutputModel<EnqueueTaskResult>> Issue([FromBody] IssueCardRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            if (!TryResolvePrefix(request.PersonType, out _, out var prefixError))
                return OutputModel.Fail<EnqueueTaskResult>(prefixError!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.CardIssue, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "卡下发任务已受理");
        }

        /// <summary>
        /// 删除卡，异步执行
        /// </summary>
        [HttpPost("delete")]
        public async Task<OutputModel<EnqueueTaskResult>> Delete([FromBody] DeleteCardRequest request, CancellationToken cancellationToken)
        {
            if (!TryResolveDevice(request.DeviceSn, out _, out var error))
                return OutputModel.Fail<EnqueueTaskResult>(error!);

            var task = await Tasks.EnqueueAsync(DeviceTaskType.CardDelete, request.DeviceSn, request, cancellationToken);
            return AcceptedTask(task, "卡删除任务已受理");
        }

        /// <summary>
        /// 查看设备上的单张卡（同步返回，不入任务队列）
        /// </summary>
        [HttpPost("get")]
        public OutputModel<CardInfoModel> Get([FromBody] QueryCardRequest request)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return OutputModel.Fail<CardInfoModel>(error!);

            var card = QueryAccessInfo.QueryCard(machine.lLoginID, request.CardId, machine.MachineSN);

            return card.Exists
                ? OutputModel.Ok(card, "查询成功")
                : OutputModel.Fail(card.Error ?? "设备上不存在该卡", OutputModel.ErrTypeShow, card);
        }

        /// <summary>
        /// 查看设备上已有的全部卡
        /// </summary>
        [HttpPost("list")]
        public OutputModel<CardListResult> List([FromBody] DeviceQueryRequest request)
        {
            if (!TryResolveDevice(request.DeviceSn, out var machine, out var error))
                return OutputModel.Fail<CardListResult>(error!);

            var cards = QueryAccessInfo.QueryCardList(machine.lLoginID, machine.MachineSN, request.Take);

            var result = new CardListResult
            {
                DeviceSn = machine.MachineSN,
                Count = cards.Count,
                Items = cards
            };

            return OutputModel.Ok(result, $"设备上有 {cards.Count} 张卡");
        }
    }
}
