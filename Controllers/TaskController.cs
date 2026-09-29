using DahuaMachineDocking.WebApi.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 设备消息任务查询接口：下发类接口返回 TaskId 后，用这些接口查看任务执行详情。
    /// 统一返回 OutputModel&lt;T&gt;。
    /// </summary>
    [ApiController]
    [Route("api/v1/task")]
    [Tags("任务查询")]
    [Produces("application/json")]
    public class TaskController : ControllerBase
    {
        private readonly DeviceTaskQueue _queue;

        public TaskController(DeviceTaskQueue queue)
        {
            _queue = queue;
        }

        /// <summary>
        /// 查询单个任务详情（按下发接口返回的 TaskId）
        /// </summary>
        /// <param name="taskId">任务标识</param>
        [HttpGet("{taskId}")]
        public async Task<OutputModel<DeviceTask>> Get(string taskId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return OutputModel.Fail<DeviceTask>("任务标识 TaskId 必填");

            var task = await _queue.GetAsync(taskId, cancellationToken);
            if (task == null)
                return OutputModel.Fail<DeviceTask>($"任务不存在：{taskId}");

            return OutputModel.Ok(task);
        }

        /// <summary>
        /// 查询任务列表（可按设备标识、状态、类型过滤）
        /// </summary>
        /// <param name="deviceSn">设备标识（可选）</param>
        /// <param name="status">任务状态：Pending/Running/Succeeded/Failed（可选）</param>
        /// <param name="taskType">任务类型（可选）</param>
        /// <param name="take">返回条数，默认 50，最大 500</param>
        [HttpGet]
        public async Task<OutputModel<TaskListResult>> List(
            [FromQuery] string? deviceSn,
            [FromQuery] DeviceTaskStatus? status,
            [FromQuery] DeviceTaskType? taskType,
            [FromQuery] int take = 50,
            CancellationToken cancellationToken = default)
        {
            var tasks = await _queue.QueryAsync(deviceSn, status, taskType, take, cancellationToken);

            var result = new TaskListResult
            {
                Count = tasks.Count,
                Items = tasks
            };

            return OutputModel.Ok(result);
        }

        /// <summary>
        /// 任务统计（各状态任务数量）
        /// </summary>
        [HttpGet("stats")]
        public async Task<OutputModel<TaskStatisticsModel>> Stats(CancellationToken cancellationToken)
        {
            var stats = await _queue.StatisticsAsync(cancellationToken);
            return OutputModel.Ok(stats);
        }
    }
}
