using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Repositories;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.Threading.Channels;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务队列。
    ///
    /// <para>
    /// 任务持久化在 SQLite / MySQL / SQL Server（由 <see cref="IDeviceTaskRepository"/> 完成），
    /// Channel 只负责投递"待执行任务标识"；
    /// 生产者：下发类接口；消费者：<see cref="DeviceTaskWorker"/>。
    /// </para>
    /// <para>
    /// 退避重试：设备离线 / 临时性错误时任务回到 Pending 并设置 <c>NextAttemptAt</c>，
    /// 到点后自动重新入队；累计次数达到 <c>MaxAttempts</c> 才置为 Failed。
    /// </para>
    /// </summary>
    public sealed class DeviceTaskQueue
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IDeviceTaskRepository _tasks;
        private readonly Channel<string> _channel;
        private readonly ILogger<DeviceTaskQueue> _logger;
        private readonly AcsTaskQueueOptions _options;

        public DeviceTaskQueue(
            IDeviceTaskRepository tasks,
            AcsTaskQueueOptions options,
            ILogger<DeviceTaskQueue> logger)
        {
            _tasks = tasks;
            _options = options;
            _logger = logger;

            _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });
        }

        /// <summary>待执行任务标识的读取端。</summary>
        public ChannelReader<string> Reader => _channel.Reader;

        /// <summary>
        /// 任务入队：落库 + 投递，立即返回任务实体（含 TaskId）。
        /// </summary>
        /// <param name="receipt">
        /// 队列模式的平台回执元数据：非空时该任务参与"整批结束后回传平台"，由
        /// <c>KrPlatformReceiptJob</c> 负责；为空则是普通任务（接口直调、不含回执）。
        /// </param>
        /// <param name="receiptBatchId">回执批次标识（一轮平台同步 = 一个批次）。</param>
        public async Task<DeviceTask> EnqueueAsync(
            DeviceTaskType type,
            string deviceSn,
            object? payload,
            CancellationToken cancellationToken = default,
            string? source = null,
            string? description = null,
            PlatformReceiptMeta? receipt = null,
            string? receiptBatchId = null)
        {
            var task = new DeviceTask
            {
                TaskId = Guid.NewGuid().ToString("D"),
                DeviceSn = (deviceSn ?? string.Empty).Trim(),
                TaskType = type,
                Status = DeviceTaskStatus.Pending,
                PayloadJson = payload == null ? null : JsonSerializer.Serialize(payload, JsonOptions),
                MaxAttempts = Math.Max(_options.MaxAttempts, 1),
                Source = source,
                Description = description,
                ReceiptState = receipt == null ? null : PlatformReceiptState.Pending,
                ReceiptBatchId = receipt == null ? null : receiptBatchId,
                ReceiptChannel = receipt?.Channel.ToString(),
                ReceiptMetaJson = receipt == null ? null : JsonSerializer.Serialize(receipt, JsonOptions),
                CreatedAt = DateTime.Now
            };

            await _tasks.InsertAsync(task, cancellationToken);

            if (!TryDispatch(task.TaskId))
            {
                _logger.LogError("任务 {TaskId} 投递失败", task.TaskId);
                await UpdateAsync(task.TaskId, t =>
                {
                    t.Status = DeviceTaskStatus.Failed;
                    t.ErrorMessage = "任务队列不可用，投递失败";
                    t.FinishedAt = DateTime.Now;
                }, cancellationToken);
            }

            await _tasks.TrimAsync(_options.CompletedRetentionDays, _options.MaxRetained, cancellationToken);
            return task;
        }

        /// <summary>按任务标识取任务详情。</summary>
        public Task<DeviceTask?> GetAsync(string? taskId, CancellationToken cancellationToken = default)
            => _tasks.GetAsync(taskId, cancellationToken);

        /// <summary>查询任务列表（按入队时间倒序）。</summary>
        public Task<List<DeviceTask>> QueryAsync(
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            int take = 50,
            CancellationToken cancellationToken = default)
            => _tasks.QueryAsync(deviceSn, status, type, take, cancellationToken);

        /// <summary>分页查询任务。</summary>
        public Task<DeviceTaskPageResult> QueryPagedAsync(
            int pageIndex,
            int pageSize,
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            CancellationToken cancellationToken = default)
            => _tasks.QueryPagedAsync(pageIndex, pageSize, deviceSn, status, type, cancellationToken);

        /// <summary>按任务标识更新任务（加载 → 修改 → 保存）。</summary>
        public Task UpdateAsync(string taskId, Action<DeviceTask> mutate, CancellationToken cancellationToken = default)
            => _tasks.UpdateAsync(taskId, mutate, cancellationToken);

        /// <summary>
        /// 取待回执的任务（队列模式）：已到重试时间、按入队时间升序。
        /// 回执任务按 <c>ReceiptBatchId</c> 分组后判断整批是否都已结束。
        /// </summary>
        public Task<List<DeviceTask>> QueryReceiptPendingAsync(int take, CancellationToken cancellationToken = default)
            => _tasks.QueryReceiptPendingAsync(take, cancellationToken);

        /// <summary>取指定回执批次的全部任务（回执任务据此判断"整批是否都已结束"）。</summary>
        public Task<List<DeviceTask>> QueryReceiptByBatchAsync(string? batchId, CancellationToken cancellationToken = default)
            => _tasks.QueryReceiptByBatchAsync(batchId, cancellationToken);

        /// <summary>批量更新回执状态（回执成功后置 Sent，失败退避或终止）。</summary>
        public Task UpdateReceiptAsync(
            IReadOnlyCollection<string> taskIds,
            string state,
            bool incrementAttempts = false,
            DateTime? nextAttemptAt = null,
            CancellationToken cancellationToken = default)
            => _tasks.UpdateReceiptAsync(taskIds, state, incrementAttempts, nextAttemptAt, cancellationToken);

        /// <summary>
        /// 把回执失败的任务重置为待回执（人工重发）：清零重试次数、清空下次尝试时间。
        /// 由 <c>POST /api/tasks/receipts/retry</c> 调用。
        /// </summary>
        public Task<int> ResetReceiptFailedAsync(int take = 500, CancellationToken cancellationToken = default)
            => _tasks.ResetReceiptFailedAsync(take, cancellationToken);

        /// <summary>重新排队一个失败 / 已取消的任务。</summary>
        public async Task<bool> RetryAsync(string taskId, CancellationToken cancellationToken = default)
        {
            if (!await _tasks.TryResetForRetryAsync(taskId, cancellationToken))
            {
                return false;
            }

            TryDispatch(taskId);
            _logger.LogInformation("任务 {TaskId} 已重新排队", taskId);
            return true;
        }

        /// <summary>取消一个尚未执行（Pending）的任务。</summary>
        public Task<bool> CancelAsync(string taskId, CancellationToken cancellationToken = default)
            => _tasks.CancelAsync(taskId, cancellationToken);

        /// <summary>延后一段时间后重新入队（用于设备离线退避）。</summary>
        public void RequeueAfter(string taskId, TimeSpan delay)
        {
            if (delay <= TimeSpan.Zero)
            {
                TryDispatch(taskId);
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay);
                }
                catch
                {
                    // 应用停止
                }

                TryDispatch(taskId);
            });
        }

        /// <summary>
        /// 设备掉线时处理未完成任务：
        /// 未超过 <c>MaxAttempts</c> 的延后重试（等设备重连），超限才置为失败。
        /// </summary>
        public async Task<int> FailUnfinishedByDeviceAsync(string deviceSn, string reason, CancellationToken cancellationToken = default)
        {
            var (deferred, delay, total) = await _tasks.FailUnfinishedByDeviceAsync(
                deviceSn, reason, _options.OfflineRetrySeconds, cancellationToken);

            foreach (var taskId in deferred)
            {
                RequeueAfter(taskId, delay);
            }

            if (total > 0)
            {
                _logger.LogWarning(
                    "设备 {DeviceSn} 掉线：{Deferred} 个任务延后重试，{Failed} 个任务置为失败（{Reason}）",
                    deviceSn?.Trim(), deferred.Count, total - deferred.Count, reason);
            }

            return total;
        }

        /// <summary>任务统计。</summary>
        public async Task<TaskStatisticsModel> StatisticsAsync(CancellationToken cancellationToken = default)
        {
            var stats = await _tasks.QueryStatisticsAsync(cancellationToken);
            stats.MaxRetained = _options.MaxRetained;
            return stats;
        }

        /// <summary>应用重启时把未执行完（Pending / Running）的任务重新投递。</summary>
        public async Task<int> RequeueUnfinishedAsync(CancellationToken cancellationToken = default)
        {
            var unfinished = await _tasks.ResetUnfinishedAsync(cancellationToken);
            int count = 0;
            var now = DateTime.Now;

            foreach (var task in unfinished)
            {
                if (task.NextAttemptAt is { } next && next > now)
                {
                    // 退避未到点：延后投递，不占用消费者
                    RequeueAfter(task.TaskId, next - now);
                    count++;
                    continue;
                }

                if (TryDispatch(task.TaskId))
                    count++;
            }

            return count;
        }

        private bool TryDispatch(string taskId) => _channel.Writer.TryWrite(taskId);
    }
}
