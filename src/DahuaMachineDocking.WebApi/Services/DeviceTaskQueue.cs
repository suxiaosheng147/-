using DahuaMachineDocking.WebApi.Data;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Threading.Channels;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务队列。
    ///
    /// <para>
    /// 任务持久化在 SQLite / MySQL / SQL Server，Channel 只负责投递"待执行任务标识"；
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

        private readonly IDbContextFactory<DeviceTaskDbContext> _dbFactory;
        private readonly Channel<string> _channel;
        private readonly ILogger<DeviceTaskQueue> _logger;
        private readonly AcsTaskQueueOptions _options;

        public DeviceTaskQueue(
            IDbContextFactory<DeviceTaskDbContext> dbFactory,
            AcsTaskQueueOptions options,
            ILogger<DeviceTaskQueue> logger)
        {
            _dbFactory = dbFactory;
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
        /// <c>Customize/PlatformReceiptJob</c> 负责；为空则是普通任务（接口直调、不含回执）。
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

            await using (var db = await _dbFactory.CreateDbContextAsync(cancellationToken))
            {
                db.DeviceTasks.Add(task);
                await db.SaveChangesAsync(cancellationToken);
            }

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

            await TrimAsync(cancellationToken);
            return task;
        }

        /// <summary>按任务标识取任务详情。</summary>
        public async Task<DeviceTask?> GetAsync(string? taskId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            string id = taskId.Trim();
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            return await db.DeviceTasks.AsNoTracking().FirstOrDefaultAsync(t => t.TaskId == id, cancellationToken);
        }

        /// <summary>查询任务列表（按入队时间倒序）。</summary>
        public async Task<List<DeviceTask>> QueryAsync(
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            int take = 50,
            CancellationToken cancellationToken = default)
        {
            if (take <= 0) take = 50;
            if (take > 500) take = 500;

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            return await Filter(db.DeviceTasks.AsNoTracking(), deviceSn, status, type)
                .OrderByDescending(t => t.CreatedAt)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        /// <summary>分页查询任务。</summary>
        public async Task<DeviceTaskPageResult> QueryPagedAsync(
            int pageIndex,
            int pageSize,
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            CancellationToken cancellationToken = default)
        {
            if (pageIndex < 1) pageIndex = 1;
            if (pageSize <= 0) pageSize = 50;
            if (pageSize > 500) pageSize = 500;

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var query = Filter(db.DeviceTasks.AsNoTracking(), deviceSn, status, type);

            var total = await query.LongCountAsync(cancellationToken);

            var items = await query
                .OrderByDescending(t => t.CreatedAt)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return new DeviceTaskPageResult
            {
                Total = total,
                PageIndex = pageIndex,
                PageSize = pageSize,
                Items = items,
            };
        }

        /// <summary>按任务标识更新任务（加载 → 修改 → 保存）。</summary>
        public async Task UpdateAsync(string taskId, Action<DeviceTask> mutate, CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var task = await db.DeviceTasks.FirstOrDefaultAsync(t => t.TaskId == taskId, cancellationToken);
            if (task == null)
                return;

            mutate(task);
            await db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 取待回执的任务（队列模式）：已到重试时间、按入队时间升序。
        /// 回执任务按 <c>ReceiptBatchId</c> 分组后判断整批是否都已结束。
        /// </summary>
        public async Task<List<DeviceTask>> QueryReceiptPendingAsync(int take, CancellationToken cancellationToken = default)
        {
            if (take <= 0)
            {
                take = 500;
            }

            DateTime now = DateTime.Now;

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            return await db.DeviceTasks
                .AsNoTracking()
                .Where(t => t.ReceiptState == PlatformReceiptState.Pending &&
                            (t.ReceiptNextAttemptAt == null || t.ReceiptNextAttemptAt <= now))
                .OrderBy(t => t.CreatedAt)
                .Take(take)
                .ToListAsync(cancellationToken);
        }

        /// <summary>取指定回执批次的全部任务（回执任务据此判断"整批是否都已结束"）。</summary>
        public async Task<List<DeviceTask>> QueryReceiptByBatchAsync(string? batchId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(batchId))
            {
                return new List<DeviceTask>();
            }

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            return await db.DeviceTasks
                .AsNoTracking()
                .Where(t => t.ReceiptBatchId == batchId)
                .OrderBy(t => t.CreatedAt)
                .ToListAsync(cancellationToken);
        }

        /// <summary>批量更新回执状态（回执成功后置 Sent，失败退避或终止）。</summary>
        public async Task UpdateReceiptAsync(
            IReadOnlyCollection<string> taskIds,
            string state,
            bool incrementAttempts = false,
            DateTime? nextAttemptAt = null,
            CancellationToken cancellationToken = default)
        {
            if (taskIds.Count == 0)
            {
                return;
            }

            var ids = taskIds as ISet<string> ?? taskIds.ToHashSet(StringComparer.OrdinalIgnoreCase);

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var tasks = await db.DeviceTasks
                .Where(t => ids.Contains(t.TaskId))
                .ToListAsync(cancellationToken);

            foreach (var task in tasks)
            {
                task.ReceiptState = state;
                task.ReceiptNextAttemptAt = nextAttemptAt;

                if (incrementAttempts)
                {
                    task.ReceiptAttempts++;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 把回执失败的任务重置为待回执（人工重发）：清零重试次数、清空下次尝试时间。
        /// 由 <c>POST /api/tasks/receipts/retry</c> 调用。
        /// </summary>
        public async Task<int> ResetReceiptFailedAsync(int take = 500, CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var tasks = await db.DeviceTasks
                .Where(t => t.ReceiptState == PlatformReceiptState.Failed)
                .OrderBy(t => t.CreatedAt)
                .Take(Math.Max(take, 1))
                .ToListAsync(cancellationToken);

            if (tasks.Count == 0)
            {
                return 0;
            }

            foreach (var task in tasks)
            {
                task.ReceiptState = PlatformReceiptState.Pending;
                task.ReceiptAttempts = 0;
                task.ReceiptNextAttemptAt = null;
            }

            await db.SaveChangesAsync(cancellationToken);
            return tasks.Count;
        }

        /// <summary>重新排队一个失败 / 已取消的任务。</summary>
        public async Task<bool> RetryAsync(string taskId, CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var task = await db.DeviceTasks.FirstOrDefaultAsync(t => t.TaskId == taskId, cancellationToken);

            if (task == null)
                return false;

            if (task.Status is not (DeviceTaskStatus.Failed or DeviceTaskStatus.Canceled))
                return false;

            task.Status = DeviceTaskStatus.Pending;
            task.ErrorMessage = null;
            task.StartedAt = null;
            task.FinishedAt = null;
            task.NextAttemptAt = null;

            await db.SaveChangesAsync(cancellationToken);

            TryDispatch(task.TaskId);

            _logger.LogInformation("任务 {TaskId} 已重新排队", task.TaskId);
            return true;
        }

        /// <summary>取消一个尚未执行（Pending）的任务。</summary>
        public async Task<bool> CancelAsync(string taskId, CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var task = await db.DeviceTasks.FirstOrDefaultAsync(t => t.TaskId == taskId, cancellationToken);

            if (task == null || task.Status != DeviceTaskStatus.Pending)
                return false;

            task.Status = DeviceTaskStatus.Canceled;
            task.ErrorMessage = "调用方取消";
            task.FinishedAt = DateTime.Now;
            task.NextAttemptAt = null;

            await db.SaveChangesAsync(cancellationToken);
            return true;
        }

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
            if (string.IsNullOrWhiteSpace(deviceSn))
                return 0;

            string sn = deviceSn.Trim();
            DateTime now = DateTime.Now;
            TimeSpan delay = TimeSpan.FromSeconds(Math.Max(_options.OfflineRetrySeconds, 5));

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var unfinished = await db.DeviceTasks
                .Where(t => t.DeviceSn == sn &&
                            (t.Status == DeviceTaskStatus.Pending || t.Status == DeviceTaskStatus.Running))
                .ToListAsync(cancellationToken);

            if (unfinished.Count == 0)
                return 0;

            var deferred = new List<string>();
            int failed = 0;

            foreach (var task in unfinished)
            {
                if (task.Attempts >= Math.Max(task.MaxAttempts, 1))
                {
                    task.Status = DeviceTaskStatus.Failed;
                    task.ErrorMessage = reason;
                    task.FinishedAt = now;
                    failed++;
                    continue;
                }

                task.Status = DeviceTaskStatus.Pending;
                task.ErrorMessage = reason;
                task.NextAttemptAt = now.Add(delay);
                task.StartedAt = null;
                deferred.Add(task.TaskId);
            }

            await db.SaveChangesAsync(cancellationToken);

            foreach (var taskId in deferred)
            {
                RequeueAfter(taskId, delay);
            }

            _logger.LogWarning(
                "设备 {DeviceSn} 掉线：{Deferred} 个任务延后重试，{Failed} 个任务置为失败（{Reason}）",
                sn, deferred.Count, failed, reason);

            return unfinished.Count;
        }

        /// <summary>任务统计。</summary>
        public async Task<TaskStatisticsModel> StatisticsAsync(CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            return new TaskStatisticsModel
            {
                Total = await db.DeviceTasks.CountAsync(cancellationToken),
                Pending = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Pending, cancellationToken),
                Running = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Running, cancellationToken),
                Succeeded = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Succeeded, cancellationToken),
                Failed = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Failed, cancellationToken),
                Canceled = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Canceled, cancellationToken),
                MaxRetained = _options.MaxRetained,
                ReceiptPending = await db.DeviceTasks.CountAsync(t => t.ReceiptState == PlatformReceiptState.Pending, cancellationToken),
                ReceiptFailed = await db.DeviceTasks.CountAsync(t => t.ReceiptState == PlatformReceiptState.Failed, cancellationToken)
            };
        }

        /// <summary>应用重启时把未执行完（Pending / Running）的任务重新投递。</summary>
        public async Task<int> RequeueUnfinishedAsync(CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var unfinished = await db.DeviceTasks
                .Where(t => t.Status == DeviceTaskStatus.Pending || t.Status == DeviceTaskStatus.Running)
                .OrderBy(t => t.CreatedAt)
                .ToListAsync(cancellationToken);

            int count = 0;
            var now = DateTime.Now;

            foreach (var task in unfinished)
            {
                // Running 的任务是上次进程异常退出遗留的，重置为 Pending 再执行
                task.Status = DeviceTaskStatus.Pending;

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

            await db.SaveChangesAsync(cancellationToken);
            return count;
        }

        private bool TryDispatch(string taskId) => _channel.Writer.TryWrite(taskId);

        private static IQueryable<DeviceTask> Filter(
            IQueryable<DeviceTask> query,
            string? deviceSn,
            DeviceTaskStatus? status,
            DeviceTaskType? type)
        {
            if (!string.IsNullOrWhiteSpace(deviceSn))
            {
                string sn = deviceSn.Trim();
                query = query.Where(t => t.DeviceSn == sn);
            }

            if (status.HasValue)
                query = query.Where(t => t.Status == status.Value);

            if (type.HasValue)
                query = query.Where(t => t.TaskType == type.Value);

            return query;
        }

        /// <summary>
        /// 清理已结束任务：先按保留天数，再按条数上限兜底。
        ///
        /// <para>
        /// <b>待回执任务不参与清理</b>（队列模式）：它们虽然已结束，但结果还没回传平台，
        /// 删掉会让该批次的回执缺项，平台侧就永远等不到这几条的结果。
        /// </para>
        /// </summary>
        private async Task TrimAsync(CancellationToken cancellationToken)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var finishedStatuses = new[] { DeviceTaskStatus.Succeeded, DeviceTaskStatus.Failed, DeviceTaskStatus.Canceled };

            if (_options.CompletedRetentionDays > 0)
            {
                var threshold = DateTime.Now.AddDays(-_options.CompletedRetentionDays);

                var expired = await db.DeviceTasks
                    .Where(t => finishedStatuses.Contains(t.Status) &&
                                t.FinishedAt != null &&
                                t.FinishedAt < threshold &&
                                (t.ReceiptState == null || t.ReceiptState != PlatformReceiptState.Pending))
                    .Take(2000)
                    .ToListAsync(cancellationToken);

                if (expired.Count > 0)
                {
                    db.DeviceTasks.RemoveRange(expired);
                    await db.SaveChangesAsync(cancellationToken);
                    _logger.LogInformation("清理过期任务 {Count} 条（保留 {Days} 天）", expired.Count, _options.CompletedRetentionDays);
                }
            }

            int maxRetained = Math.Max(_options.MaxRetained, 1);
            int total = await db.DeviceTasks.CountAsync(cancellationToken);

            if (total <= maxRetained)
                return;

            int removeCount = total - maxRetained;
            var stale = await db.DeviceTasks
                .Where(t => finishedStatuses.Contains(t.Status) &&
                            (t.ReceiptState == null || t.ReceiptState != PlatformReceiptState.Pending))
                .OrderBy(t => t.CreatedAt)
                .Take(removeCount)
                .ToListAsync(cancellationToken);

            if (stale.Count == 0)
                return;

            db.DeviceTasks.RemoveRange(stale);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
