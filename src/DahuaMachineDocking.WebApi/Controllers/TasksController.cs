using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.WebApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 异步下发任务接口：查询、分页、重试、取消。
    ///
    /// <para>
    /// 下发类接口入队后返回 <c>taskId</c>，用这些接口查看执行结果；
    /// 设备离线 / 临时性错误会按 <c>MaxAttempts</c> 自动退避重试，超限才置为 Failed。
    /// </para>
    /// </summary>
    [ApiController]
    [Route("api/tasks")]
    [Tags("任务")]
    [Produces("application/json")]
    public sealed class TasksController : ControllerBase
    {
        private readonly DeviceTaskQueue _queue;
        private readonly IPlatformReceiptAdmin _receipts;

        public TasksController(DeviceTaskQueue queue, IPlatformReceiptAdmin receipts)
        {
            _queue = queue;
            _receipts = receipts;
        }

        /// <summary>查询单个任务的执行结果。</summary>
        [HttpGet("{taskId}")]
        public async Task<ActionResult<ApiResponse<DeviceTask>>> GetAsync(
            string taskId,
            CancellationToken cancellationToken)
        {
            var task = await _queue.GetAsync(taskId, cancellationToken);

            if (task == null)
            {
                return NotFound(ApiResponse<DeviceTask>.Fail(StatusCodes.Status404NotFound, $"任务不存在：{taskId}"));
            }

            return Ok(ApiResponse<DeviceTask>.Ok(task));
        }

        /// <summary>按条件列出任务（最新在前）。</summary>
        [HttpGet]
        public async Task<ApiResponse<TaskListResult>> ListAsync(
            [FromQuery] string? deviceSn,
            [FromQuery] DeviceTaskStatus? status,
            [FromQuery] DeviceTaskType? taskType,
            [FromQuery] int take = 50,
            CancellationToken cancellationToken = default)
        {
            var items = await _queue.QueryAsync(deviceSn, status, taskType, take, cancellationToken);

            return ApiResponse<TaskListResult>.Ok(new TaskListResult
            {
                Count = items.Count,
                Items = items,
            });
        }

        /// <summary>分页查询任务。</summary>
        [HttpGet("page")]
        public async Task<ApiResponse<DeviceTaskPageResult>> PageAsync(
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 50,
            [FromQuery] string? deviceSn = null,
            [FromQuery] DeviceTaskStatus? status = null,
            [FromQuery] DeviceTaskType? taskType = null,
            CancellationToken cancellationToken = default)
            => ApiResponse<DeviceTaskPageResult>.Ok(
                await _queue.QueryPagedAsync(pageIndex, pageSize, deviceSn, status, taskType, cancellationToken));

        /// <summary>任务统计（各状态数量 + 保留上限）。</summary>
        [HttpGet("stats")]
        public async Task<ApiResponse<TaskStatisticsModel>> StatsAsync(CancellationToken cancellationToken)
            => ApiResponse<TaskStatisticsModel>.Ok(await _queue.StatisticsAsync(cancellationToken));

        /// <summary>重新排队一个失败 / 已取消的任务。</summary>
        [HttpPost("{taskId}/retry")]
        public async Task<ActionResult<ApiResponse<object?>>> RetryAsync(
            string taskId,
            CancellationToken cancellationToken)
        {
            var ok = await _queue.RetryAsync(taskId, cancellationToken);

            if (!ok)
            {
                return BadRequest(ApiResponse<object?>.Fail(
                    StatusCodes.Status400BadRequest,
                    $"任务不存在或当前状态不允许重试（仅 Failed / Canceled 可重试）：{taskId}"));
            }

            return Ok(ApiResponse<object?>.Ok(null, "任务已重新排队"));
        }

        /// <summary>取消一个尚未执行（Pending）的任务。</summary>
        [HttpDelete("{taskId}")]
        public async Task<ActionResult<ApiResponse<object?>>> CancelAsync(
            string taskId,
            CancellationToken cancellationToken)
        {
            var ok = await _queue.CancelAsync(taskId, cancellationToken);

            if (!ok)
            {
                return BadRequest(ApiResponse<object?>.Fail(
                    StatusCodes.Status400BadRequest,
                    $"任务不存在或当前状态不允许取消（仅 Pending 可取消）：{taskId}"));
            }

            return Ok(ApiResponse<object?>.Ok(null, "任务已取消"));
        }

        /// <summary>
        /// 重发 KR 平台回执（队列模式）：把回执失败的记录重新置为待回执，由 <c>KrPlatformReceiptJob</c> 再发一次。
        ///
        /// <para>
        /// 用于平台接口一度不可达、回执重试用尽（<c>KrPlatformReceipts.State=Failed</c>）后的人工补救。
        /// 队列模式未启用时没有这类记录，返回 0 条。
        /// </para>
        /// </summary>
        [HttpPost("receipts/retry")]
        public async Task<ApiResponse<ReceiptRetryResult>> RetryReceiptsAsync(
            [FromQuery] int take = 500,
            CancellationToken cancellationToken = default)
        {
            int count = await _receipts.ResetFailedAsync(take, cancellationToken);

            return ApiResponse<ReceiptRetryResult>.Ok(
                new ReceiptRetryResult { Reset = count },
                count > 0 ? $"已重置 {count} 条待回执任务" : "没有回执失败的任务");
        }
    }
}
