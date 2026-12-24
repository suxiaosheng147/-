using DahuaMachineDocking.Repository.Contexts;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Models;
using Microsoft.Extensions.Logging;

namespace DahuaMachineDocking.Repository.Repositories
{
    /// <summary>
    /// 设备消息任务库仓储实现（Sqlite / MySql / SqlServer）。
    /// </summary>
    public sealed class DeviceTaskRepository
        : RepositoryBase<DeviceTask, DeviceTaskDbContext>, IDeviceTaskRepository
    {
        private static readonly DeviceTaskStatus[] FinishedStatuses =
        {
            DeviceTaskStatus.Succeeded, DeviceTaskStatus.Failed, DeviceTaskStatus.Canceled
        };

        private readonly ILogger<DeviceTaskRepository> _logger;

        public DeviceTaskRepository(
            IDbContextFactory<DeviceTaskDbContext> factory,
            ILogger<DeviceTaskRepository> logger) : base(factory)
        {
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task EnsureSchemaAsync(CancellationToken ct = default)
        {
            await WithContextAsync(async db =>
            {
                await db.Database.EnsureCreatedAsync(ct);
                await AddMissingColumnsAsync(db, ct);
                return 0;
            }, ct: ct);
        }

        /// <summary>
        /// 老库补列（幂等）：列已存在时忽略异常。
        /// 语句按 provider 生成——SQL Server 不接受 ADD COLUMN 里的 COLUMN 关键字。
        /// </summary>
        private static async Task AddMissingColumnsAsync(DeviceTaskDbContext db, CancellationToken ct)
        {
            var isSqlServer = db.Database.IsSqlServer();
            var isMySql = db.Database.IsMySql();

            var statements = isSqlServer
                ? new[]
                {
                    "ALTER TABLE DeviceTasks ADD NextAttemptAt datetime2 NULL",
                    "ALTER TABLE DeviceTasks ADD MaxAttempts int NOT NULL DEFAULT 3",
                    "ALTER TABLE DeviceTasks ADD Source nvarchar(64) NULL",
                    "ALTER TABLE DeviceTasks ADD Description nvarchar(512) NULL",
                    "ALTER TABLE DeviceTasks ADD DeviceSuccess bit NULL",
                    "ALTER TABLE DeviceTasks ADD ReceiptState nvarchar(16) NULL",
                    "ALTER TABLE DeviceTasks ADD ReceiptBatchId nvarchar(64) NULL",
                    "ALTER TABLE DeviceTasks ADD ReceiptChannel nvarchar(32) NULL",
                    "ALTER TABLE DeviceTasks ADD ReceiptMetaJson nvarchar(max) NULL",
                    "ALTER TABLE DeviceTasks ADD ReceiptAttempts int NOT NULL DEFAULT 0",
                    "ALTER TABLE DeviceTasks ADD ReceiptNextAttemptAt datetime2 NULL",
                }
                : isMySql
                    ? new[]
                    {
                        "ALTER TABLE DeviceTasks ADD COLUMN NextAttemptAt DATETIME(6) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN MaxAttempts INT NOT NULL DEFAULT 3",
                        "ALTER TABLE DeviceTasks ADD COLUMN Source VARCHAR(64) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN Description VARCHAR(512) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN DeviceSuccess TINYINT(1) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptState VARCHAR(16) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptBatchId VARCHAR(64) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptChannel VARCHAR(32) NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptMetaJson LONGTEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptAttempts INT NOT NULL DEFAULT 0",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptNextAttemptAt DATETIME(6) NULL",
                    }
                    : new[]
                    {
                        "ALTER TABLE DeviceTasks ADD COLUMN NextAttemptAt TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN MaxAttempts INTEGER NOT NULL DEFAULT 3",
                        "ALTER TABLE DeviceTasks ADD COLUMN Source TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN Description TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN DeviceSuccess INTEGER NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptState TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptBatchId TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptChannel TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptMetaJson TEXT NULL",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptAttempts INTEGER NOT NULL DEFAULT 0",
                        "ALTER TABLE DeviceTasks ADD COLUMN ReceiptNextAttemptAt TEXT NULL",
                    };

            foreach (var sql in statements)
            {
                try
                {
                    await db.Database.ExecuteSqlRawAsync(sql, ct);
                }
                catch
                {
                    // 列已存在（含刚建好的新库）—— 忽略
                }
            }
        }

        /// <inheritdoc />
        public Task InsertAsync(DeviceTask task, CancellationToken ct = default)
            => AddAsync(task, ct);

        /// <inheritdoc />
        public Task<DeviceTask?> GetAsync(string? taskId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
            {
                return Task.FromResult<DeviceTask?>(null);
            }

            string id = taskId.Trim();
            return FindAsync(t => t.TaskId == id, asNoTracking: true, ct: ct);
        }

        /// <inheritdoc />
        public Task<List<DeviceTask>> QueryAsync(
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            int take = 50,
            CancellationToken ct = default)
        {
            if (take <= 0) take = 50;
            if (take > 500) take = 500;

            return WithContextAsync(async db =>
                await Filter(db.DeviceTasks.AsNoTracking(), deviceSn, status, type)
                    .OrderByDescending(t => t.CreatedAt)
                    .Take(take)
                    .ToListAsync(ct), ct: ct);
        }

        /// <inheritdoc />
        public Task<DeviceTaskPageResult> QueryPagedAsync(
            int pageIndex,
            int pageSize,
            string? deviceSn = null,
            DeviceTaskStatus? status = null,
            DeviceTaskType? type = null,
            CancellationToken ct = default)
        {
            if (pageIndex < 1) pageIndex = 1;
            if (pageSize <= 0) pageSize = 50;
            if (pageSize > 500) pageSize = 500;

            return WithContextAsync(async db =>
            {
                var query = Filter(db.DeviceTasks.AsNoTracking(), deviceSn, status, type);

                var total = await query.LongCountAsync(ct);

                var items = await query
                    .OrderByDescending(t => t.CreatedAt)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync(ct);

                return new DeviceTaskPageResult
                {
                    Total = total,
                    PageIndex = pageIndex,
                    PageSize = pageSize,
                    Items = items,
                };
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task UpdateAsync(string taskId, Action<DeviceTask> mutate, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var task = await db.DeviceTasks.FirstOrDefaultAsync(t => t.TaskId == taskId, ct);
                if (task == null)
                {
                    return 0;
                }

                mutate(task);
                await db.SaveChangesAsync(ct);
                return 0;
            }, ct: ct);

        /// <inheritdoc />
        public Task<List<DeviceTask>> QueryReceiptPendingAsync(int take, CancellationToken ct = default)
        {
            if (take <= 0)
            {
                take = 500;
            }

            DateTime now = DateTime.Now;

            return WithContextAsync(async db =>
                await db.DeviceTasks
                    .AsNoTracking()
                    .Where(t => t.ReceiptState == PlatformReceiptState.Pending &&
                                (t.ReceiptNextAttemptAt == null || t.ReceiptNextAttemptAt <= now))
                    .OrderBy(t => t.CreatedAt)
                    .Take(take)
                    .ToListAsync(ct), ct: ct);
        }

        /// <inheritdoc />
        public Task<List<DeviceTask>> QueryReceiptByBatchAsync(string? batchId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(batchId))
            {
                return Task.FromResult(new List<DeviceTask>());
            }

            return WithContextAsync(async db =>
                await db.DeviceTasks
                    .AsNoTracking()
                    .Where(t => t.ReceiptBatchId == batchId)
                    .OrderBy(t => t.CreatedAt)
                    .ToListAsync(ct), ct: ct);
        }

        /// <inheritdoc />
        public Task UpdateReceiptAsync(
            IReadOnlyCollection<string> taskIds,
            string state,
            bool incrementAttempts = false,
            DateTime? nextAttemptAt = null,
            CancellationToken ct = default)
        {
            if (taskIds.Count == 0)
            {
                return Task.CompletedTask;
            }

            var ids = taskIds as ISet<string> ?? taskIds.ToHashSet(StringComparer.OrdinalIgnoreCase);

            return WithContextAsync(async db =>
            {
                var tasks = await db.DeviceTasks
                    .Where(t => ids.Contains(t.TaskId))
                    .ToListAsync(ct);

                foreach (var task in tasks)
                {
                    task.ReceiptState = state;
                    task.ReceiptNextAttemptAt = nextAttemptAt;

                    if (incrementAttempts)
                    {
                        task.ReceiptAttempts++;
                    }
                }

                await db.SaveChangesAsync(ct);
                return 0;
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<int> ResetReceiptFailedAsync(int take = 500, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var tasks = await db.DeviceTasks
                    .Where(t => t.ReceiptState == PlatformReceiptState.Failed)
                    .OrderBy(t => t.CreatedAt)
                    .Take(Math.Max(take, 1))
                    .ToListAsync(ct);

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

                await db.SaveChangesAsync(ct);
                return tasks.Count;
            }, ct: ct);

        /// <inheritdoc />
        public Task<bool> TryResetForRetryAsync(string taskId, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var task = await db.DeviceTasks.FirstOrDefaultAsync(t => t.TaskId == taskId, ct);

                if (task == null || task.Status is not (DeviceTaskStatus.Failed or DeviceTaskStatus.Canceled))
                {
                    return false;
                }

                task.Status = DeviceTaskStatus.Pending;
                task.ErrorMessage = null;
                task.StartedAt = null;
                task.FinishedAt = null;
                task.NextAttemptAt = null;

                await db.SaveChangesAsync(ct);
                return true;
            }, ct: ct);

        /// <inheritdoc />
        public Task<bool> CancelAsync(string taskId, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var task = await db.DeviceTasks.FirstOrDefaultAsync(t => t.TaskId == taskId, ct);

                if (task == null || task.Status != DeviceTaskStatus.Pending)
                {
                    return false;
                }

                task.Status = DeviceTaskStatus.Canceled;
                task.ErrorMessage = "调用方取消";
                task.FinishedAt = DateTime.Now;
                task.NextAttemptAt = null;

                await db.SaveChangesAsync(ct);
                return true;
            }, ct: ct);

        /// <inheritdoc />
        public Task<(List<string> DeferredTaskIds, TimeSpan Delay, int Total)> FailUnfinishedByDeviceAsync(
            string deviceSn,
            string reason,
            int offlineRetrySeconds,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
            {
                return Task.FromResult<(List<string>, TimeSpan, int)>((new List<string>(), TimeSpan.Zero, 0));
            }

            string sn = deviceSn.Trim();
            DateTime now = DateTime.Now;
            TimeSpan delay = TimeSpan.FromSeconds(Math.Max(offlineRetrySeconds, 5));

            return WithContextAsync(async db =>
            {
                var unfinished = await db.DeviceTasks
                    .Where(t => t.DeviceSn == sn &&
                                (t.Status == DeviceTaskStatus.Pending || t.Status == DeviceTaskStatus.Running))
                    .ToListAsync(ct);

                if (unfinished.Count == 0)
                {
                    return (new List<string>(), delay, 0);
                }

                var deferred = new List<string>();

                foreach (var task in unfinished)
                {
                    if (task.Attempts >= Math.Max(task.MaxAttempts, 1))
                    {
                        task.Status = DeviceTaskStatus.Failed;
                        task.ErrorMessage = reason;
                        task.FinishedAt = now;
                        continue;
                    }

                    task.Status = DeviceTaskStatus.Pending;
                    task.ErrorMessage = reason;
                    task.NextAttemptAt = now.Add(delay);
                    task.StartedAt = null;
                    deferred.Add(task.TaskId);
                }

                await db.SaveChangesAsync(ct);
                return (deferred, delay, unfinished.Count);
            }, ct: ct);
        }

        /// <inheritdoc />
        public Task<TaskStatisticsModel> QueryStatisticsAsync(CancellationToken ct = default)
            => WithContextAsync(async db => new TaskStatisticsModel
            {
                Total = await db.DeviceTasks.CountAsync(ct),
                Pending = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Pending, ct),
                Running = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Running, ct),
                Succeeded = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Succeeded, ct),
                Failed = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Failed, ct),
                Canceled = await db.DeviceTasks.CountAsync(t => t.Status == DeviceTaskStatus.Canceled, ct),
                ReceiptPending = await db.DeviceTasks.CountAsync(t => t.ReceiptState == PlatformReceiptState.Pending, ct),
                ReceiptFailed = await db.DeviceTasks.CountAsync(t => t.ReceiptState == PlatformReceiptState.Failed, ct)
            }, ct: ct);

        /// <inheritdoc />
        public Task<List<DeviceTask>> ResetUnfinishedAsync(CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                var unfinished = await db.DeviceTasks
                    .Where(t => t.Status == DeviceTaskStatus.Pending || t.Status == DeviceTaskStatus.Running)
                    .OrderBy(t => t.CreatedAt)
                    .ToListAsync(ct);

                foreach (var task in unfinished)
                {
                    // Running 的任务是上次进程异常退出遗留的，重置为 Pending 再执行
                    task.Status = DeviceTaskStatus.Pending;
                }

                await db.SaveChangesAsync(ct);
                return unfinished;
            }, ct: ct);

        /// <inheritdoc />
        public Task TrimAsync(int completedRetentionDays, int maxRetained, CancellationToken ct = default)
            => WithContextAsync(async db =>
            {
                if (completedRetentionDays > 0)
                {
                    var threshold = DateTime.Now.AddDays(-completedRetentionDays);

                    var expired = await db.DeviceTasks
                        .Where(t => FinishedStatuses.Contains(t.Status) &&
                                    t.FinishedAt != null &&
                                    t.FinishedAt < threshold &&
                                    (t.ReceiptState == null || t.ReceiptState != PlatformReceiptState.Pending))
                        .Take(2000)
                        .ToListAsync(ct);

                    if (expired.Count > 0)
                    {
                        db.DeviceTasks.RemoveRange(expired);
                        await db.SaveChangesAsync(ct);
                        _logger.LogInformation("清理过期任务 {Count} 条（保留 {Days} 天）", expired.Count, completedRetentionDays);
                    }
                }

                int limit = Math.Max(maxRetained, 1);
                int total = await db.DeviceTasks.CountAsync(ct);

                if (total <= limit)
                {
                    return 0;
                }

                int removeCount = total - limit;
                var stale = await db.DeviceTasks
                    .Where(t => FinishedStatuses.Contains(t.Status) &&
                                (t.ReceiptState == null || t.ReceiptState != PlatformReceiptState.Pending))
                    .OrderBy(t => t.CreatedAt)
                    .Take(removeCount)
                    .ToListAsync(ct);

                if (stale.Count == 0)
                {
                    return 0;
                }

                db.DeviceTasks.RemoveRange(stale);
                await db.SaveChangesAsync(ct);
                return stale.Count;
            }, ct: ct);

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
    }
}
