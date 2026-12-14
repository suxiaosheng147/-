using DahuaMachineDocking.WebApi.Options;
using System.Diagnostics;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务消费者：从队列取任务 → 调用设备 → 回写执行结果。
    ///
    /// <para>
    /// 单消费者串行执行，避免多线程同时操作 SDK 与同一台设备。
    /// 设备离线 / 临时性错误不直接判失败：任务回到 Pending 并按 <c>OfflineRetrySeconds</c> 退避，
    /// 累计 <c>MaxAttempts</c> 次才置为 Failed。
    /// </para>
    /// </summary>
    public sealed class DeviceTaskWorker : BackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly DeviceTaskQueue _queue;
        private readonly DeviceTaskExecutor _executor;
        private readonly AcsTaskQueueOptions _options;
        private readonly ILogger<DeviceTaskWorker> _logger;

        public DeviceTaskWorker(
            DeviceTaskQueue queue,
            DeviceTaskExecutor executor,
            AcsTaskQueueOptions options,
            ILogger<DeviceTaskWorker> logger)
        {
            _queue = queue;
            _executor = executor;
            _options = options;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 与事件消费者一致：先让出启动流程，避免恢复逻辑拖住宿主启动
            await Task.Yield();

            int requeued = await _queue.RequeueUnfinishedAsync(stoppingToken);
            LogHelper.Info($"设备任务消费者已启动，恢复未完成任务 {requeued} 条");

            try
            {
                await foreach (var taskId in _queue.Reader.ReadAllAsync(stoppingToken))
                {
                    try
                    {
                        await HandleAsync(taskId, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "任务 {TaskId} 处理异常", taskId);
                        LogHelper.Error($"任务 {taskId} 处理异常：", ex);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
        }

        private async Task HandleAsync(string taskId, CancellationToken cancellationToken)
        {
            // 任务链路标识：日志里能按 taskId 串起"入队 → 执行 → 重试"
            log4net.LogicalThreadContext.Properties["traceId"] = "task:" + taskId;

            try
            {
                await HandleCoreAsync(taskId, cancellationToken);
            }
            finally
            {
                log4net.LogicalThreadContext.Properties.Remove("traceId");
            }
        }

        private async Task HandleCoreAsync(string taskId, CancellationToken cancellationToken)
        {
            var task = await _queue.GetAsync(taskId, cancellationToken);
            if (task == null)
            {
                _logger.LogWarning("任务 {TaskId} 不存在，跳过", taskId);
                return;
            }

            // 已结束的任务不重复执行（含被调用方取消的）
            if (task.Status is DeviceTaskStatus.Succeeded or DeviceTaskStatus.Failed or DeviceTaskStatus.Canceled)
                return;

            // 退避未到点：延后重新入队，不占用消费者
            if (task.NextAttemptAt is { } next && next > DateTime.Now)
            {
                _queue.RequeueAfter(taskId, next - DateTime.Now);
                return;
            }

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
                result = DeviceTaskExecutor.ExecutionResult.Fail($"执行异常：{ex.Message}", retryable: true);
            }

            stopwatch.Stop();

            var maxAttempts = Math.Max(task.MaxAttempts, 1);

            // 可重试失败（设备离线 / 临时错误）：退避重试，未超限不判失败
            if (!result.Success && result.Retryable && task.Attempts < maxAttempts)
            {
                var delay = TimeSpan.FromSeconds(Math.Max(_options.OfflineRetrySeconds, 5));

                await _queue.UpdateAsync(taskId, t =>
                {
                    t.Status = DeviceTaskStatus.Pending;
                    t.ErrorMessage = result.Message;
                    t.NextAttemptAt = DateTime.Now.Add(delay);
                    t.StartedAt = null;
                    t.FinishedAt = null;
                }, cancellationToken);

                _queue.RequeueAfter(taskId, delay);

                LogHelper.Info(
                    $"任务 {taskId}（{task.TaskType}，设备 {task.DeviceSn}）第 {task.Attempts}/{maxAttempts} 次执行失败，" +
                    $"{delay.TotalSeconds:0} 秒后重试：{result.Message}");

                return;
            }

            await _queue.UpdateAsync(taskId, t =>
            {
                t.Status = result.Success ? DeviceTaskStatus.Succeeded : DeviceTaskStatus.Failed;
                t.ResultJson = result.Data == null ? null : JsonSerializer.Serialize(result.Data, JsonOptions);
                t.ErrorMessage = result.Success ? null : result.Message;
                t.FinishedAt = DateTime.Now;
                t.ElapsedMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2);
                t.DeviceSuccess = result.Success;
                t.NextAttemptAt = null;
            }, cancellationToken);

            LogHelper.Info($"任务 {taskId}（{task.TaskType}，设备 {task.DeviceSn}）执行{(result.Success ? "成功" : "失败：" + result.Message)}，耗时 {stopwatch.ElapsedMilliseconds}ms");
        }
    }
}
