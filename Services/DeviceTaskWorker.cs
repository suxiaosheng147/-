using System.Diagnostics;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务消费者：从队列取任务 → 调用设备 → 回写执行结果。
    /// 单消费者串行执行，避免多线程同时操作 SDK 与同一台设备。
    /// </summary>
    public sealed class DeviceTaskWorker : BackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly DeviceTaskQueue _queue;
        private readonly DeviceTaskExecutor _executor;
        private readonly ILogger<DeviceTaskWorker> _logger;

        public DeviceTaskWorker(DeviceTaskQueue queue, DeviceTaskExecutor executor, ILogger<DeviceTaskWorker> logger)
        {
            _queue = queue;
            _executor = executor;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            int requeued = await _queue.RequeueUnfinishedAsync(stoppingToken);
            LogHelper.Info($"设备任务消费者已启动，恢复未完成任务 {requeued} 条");

            try
            {
                await foreach (var taskId in _queue.Reader.ReadAllAsync(stoppingToken))
                {
                    await HandleAsync(taskId, stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
        }

        private async Task HandleAsync(string taskId, CancellationToken cancellationToken)
        {
            var task = await _queue.GetAsync(taskId, cancellationToken);
            if (task == null)
            {
                _logger.LogWarning("任务 {TaskId} 不存在，跳过", taskId);
                return;
            }

            // 已结束的任务不重复执行
            if (task.Status is DeviceTaskStatus.Succeeded or DeviceTaskStatus.Failed)
                return;

            await _queue.UpdateAsync(taskId, t =>
            {
                t.Status = DeviceTaskStatus.Running;
                t.StartedAt = DateTime.Now;
                t.Attempts += 1;
                t.ErrorMessage = null;
            }, cancellationToken);

            // 重新加载以拿到最新状态与请求参数
            task = await _queue.GetAsync(taskId, cancellationToken);
            if (task == null)
                return;

            var stopwatch = Stopwatch.StartNew();
            DeviceTaskExecutor.ExecutionResult result;

            try
            {
                result = await _executor.ExecuteAsync(task, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "任务 {TaskId}（{TaskType}）执行异常", task.TaskId, task.TaskType);
                result = DeviceTaskExecutor.ExecutionResult.Fail($"执行异常：{ex.Message}");
            }

            stopwatch.Stop();

            await _queue.UpdateAsync(taskId, t =>
            {
                t.Status = result.Success ? DeviceTaskStatus.Succeeded : DeviceTaskStatus.Failed;
                t.ResultJson = result.Data == null ? null : JsonSerializer.Serialize(result.Data, JsonOptions);
                t.ErrorMessage = result.Success ? null : result.Message;
                t.FinishedAt = DateTime.Now;
                t.ElapsedMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2);
            }, cancellationToken);

            LogHelper.Info($"任务 {taskId}（{task.TaskType}，设备 {task.DeviceSn}）执行{(result.Success ? "成功" : "失败：" + result.Message)}，耗时 {stopwatch.ElapsedMilliseconds}ms");
        }
    }
}
