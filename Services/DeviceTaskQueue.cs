using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备消息任务队列。
    /// 任务持久化在 SQLite / SQL Server，队列通道只负责投递「待执行任务标识」；
    /// 生产者：下发类接口；消费者：<see cref="DeviceTaskWorker"/>。
    /// </summary>
    public sealed class DeviceTaskQueue
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IDbContextFactory<DeviceTaskDbContext> _dbFactory;
        private readonly Channel<string> _channel;
        private readonly ILogger<DeviceTaskQueue> _logger;
        private readonly int _maxRetained;

        public DeviceTaskQueue(
            IDbContextFactory<DeviceTaskDbContext> dbFactory,
            IConfiguration configuration,
            ILogger<DeviceTaskQueue> logger)
        {
            _dbFactory = dbFactory;
            _logger = logger;
            _maxRetained = configuration.GetValue("TaskQueue:MaxRetained", 5000);

            _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });
        }

        /// <summary>
        /// 待执行任务标识的读取端
        /// </summary>
        public ChannelReader<string> Reader => _channel.Reader;

        /// <summary>
        /// 任务入队：落库 + 投递，立即返回任务实体（含 TaskId）
        /// </summary>
        public async Task<DeviceTask> EnqueueAsync(DeviceTaskType type, string deviceSn, object? payload, CancellationToken cancellationToken = default)
        {
            var task = new DeviceTask
            {
                TaskId = "T" + Guid.NewGuid().ToString("N"),
                DeviceSn = (deviceSn ?? string.Empty).Trim(),
                TaskType = type,
                Status = DeviceTaskStatus.Pending,
                PayloadJson = payload == null ? null : JsonSerializer.Serialize(payload, JsonOptions),
                CreatedAt = DateTime.Now
            };

            await using (var db = await _dbFactory.CreateDbContextAsync(cancellationToken))
            {
                db.DeviceTasks.Add(task);
                await db.SaveChangesAsync(cancellationToken);
            }

            if (!_channel.Writer.TryWrite(task.TaskId))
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

        /// <summary>
        /// 按任务标识取任务详情
        /// </summary>
        public async Task<DeviceTask?> GetAsync(string? taskId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            string id = taskId.Trim();
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            return await db.DeviceTasks.AsNoTracking().FirstOrDefaultAsync(t => t.TaskId == id, cancellationToken);
        }

        /// <summary>
        /// 查询任务列表（按入队时间倒序）
        /// </summary>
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
            IQueryable<DeviceTask> query = db.DeviceTasks.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(deviceSn))
            {
                string sn = deviceSn.Trim();
                query = query.Where(t => t.DeviceSn == sn);
            }

            if (status.HasValue)
                query = query.Where(t => t.Status == status.Value);

            if (type.HasValue)
                query = query.Where(t => t.TaskType == type.Value);

            return await query.OrderByDescending(t => t.CreatedAt).Take(take).ToListAsync(cancellationToken);
        }

        /// <summary>
        /// 按任务标识更新任务（在事务内加载 → 修改 → 保存）
        /// </summary>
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
        /// 设备掉线时，把该设备尚未执行完（Pending / Running）的任务直接标记为失败。
        /// 避免它们被 worker 取出来、一路跑到 SDK 调用才报错。
        /// </summary>
        public async Task<int> FailUnfinishedByDeviceAsync(string deviceSn, string reason, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
                return 0;

            string sn = deviceSn.Trim();

            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var unfinished = await db.DeviceTasks
                .Where(t => t.DeviceSn == sn &&
                            (t.Status == DeviceTaskStatus.Pending || t.Status == DeviceTaskStatus.Running))
                .ToListAsync(cancellationToken);

            if (unfinished.Count == 0)
                return 0;

            DateTime now = DateTime.Now;
            foreach (var task in unfinished)
            {
                task.Status = DeviceTaskStatus.Failed;
                task.ErrorMessage = reason;
                task.FinishedAt = now;
            }

            await db.SaveChangesAsync(cancellationToken);
            _logger.LogWarning("设备 {DeviceSn} 掉线，已将 {Count} 个未完成任务标记为失败：{Reason}", sn, unfinished.Count, reason);
            return unfinished.Count;
        }

        /// <summary>
        /// 任务统计
        /// </summary>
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
                MaxRetained = _maxRetained
            };
        }

        /// <summary>
        /// 应用重启时把未执行完（Pending / Running）的任务重新投递，避免任务丢失。
        /// </summary>
        public async Task<int> RequeueUnfinishedAsync(CancellationToken cancellationToken = default)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var unfinished = await db.DeviceTasks
                .Where(t => t.Status == DeviceTaskStatus.Pending || t.Status == DeviceTaskStatus.Running)
                .OrderBy(t => t.CreatedAt)
                .Select(t => t.TaskId)
                .ToListAsync(cancellationToken);

            int count = 0;
            foreach (var taskId in unfinished)
            {
                // Running 的任务是上次进程异常退出遗留的，重置为 Pending 再执行
                await UpdateAsync(taskId, t => t.Status = DeviceTaskStatus.Pending, cancellationToken);

                if (_channel.Writer.TryWrite(taskId))
                    count++;
            }

            return count;
        }

        /// <summary>
        /// 超出保留上限时清理最旧的已结束任务
        /// </summary>
        private async Task TrimAsync(CancellationToken cancellationToken)
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            int total = await db.DeviceTasks.CountAsync(cancellationToken);
            if (total <= _maxRetained)
                return;

            int removeCount = total - _maxRetained;
            var stale = await db.DeviceTasks
                .Where(t => t.Status == DeviceTaskStatus.Succeeded || t.Status == DeviceTaskStatus.Failed)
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
