using DahuaMachineDocking.WebApi.Data.EventStore;
using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 抓拍事件暂存表的读写（与事件库同库）
    ///
    /// <para>
    /// 事件库用 EF <c>EnsureCreated</c> 建表，而它<b>不会给已存在的库补新表</b>，
    /// 所以这里额外提供 <see cref="EnsureSchemaAsync"/>：按 provider 手写
    /// <c>CREATE TABLE IF NOT EXISTS</c>（幂等），升级老库时自动补出 <c>SnapPendingEvents</c>
    /// </para>
    /// </summary>
    public sealed class SnapPendingStore
    {
        private readonly IDbContextFactory<AcsEventDbContext> _factory;
        private readonly AcsEventStoreOptions _storeOptions;
        private readonly ILogger<SnapPendingStore> _logger;

        public SnapPendingStore(
            IDbContextFactory<AcsEventDbContext> factory,
            AcsEventStoreOptions storeOptions,
            ILogger<SnapPendingStore> logger)
        {
            _factory = factory;
            _storeOptions = storeOptions;
            _logger = logger;
        }

        /// <summary>补建暂存表（幂等；三 provider 各自的 DDL）</summary>
        public async Task EnsureSchemaAsync(CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);

            const string table = AcsEventDbContext.SnapPendingTableName;

            var ddl = db.Database.IsSqlServer()
                ? $"""
                   IF OBJECT_ID(N'{table}', N'U') IS NULL
                   CREATE TABLE {table} (
                       Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                       DeviceId NVARCHAR(128) NOT NULL,
                       InfoJson NVARCHAR(MAX) NOT NULL,
                       PicturePath NVARCHAR(512) NULL,
                       PictureBytes INT NOT NULL DEFAULT 0,
                       Status NVARCHAR(16) NOT NULL,
                       Attempts INT NOT NULL DEFAULT 0,
                       ErrorMessage NVARCHAR(2000) NULL,
                       ResultPicturePath NVARCHAR(512) NULL,
                       EventsJson NVARCHAR(MAX) NULL,
                       ReceivedAt BIGINT NOT NULL,
                       DispatchedAt BIGINT NULL
                   );
                   IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_{table}_Status_Id')
                   CREATE INDEX IX_{table}_Status_Id ON {table} (Status, Id);
                   """
                : db.Database.IsMySql()
                    ? $"""
                       CREATE TABLE IF NOT EXISTS {table} (
                           Id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
                           DeviceId VARCHAR(128) NOT NULL,
                           InfoJson LONGTEXT NOT NULL,
                           PicturePath VARCHAR(512) NULL,
                           PictureBytes INT NOT NULL DEFAULT 0,
                           Status VARCHAR(16) NOT NULL,
                           Attempts INT NOT NULL DEFAULT 0,
                           ErrorMessage VARCHAR(2000) NULL,
                           ResultPicturePath VARCHAR(512) NULL,
                           EventsJson LONGTEXT NULL,
                           ReceivedAt BIGINT NOT NULL,
                           DispatchedAt BIGINT NULL,
                           INDEX IX_{table}_Status_Id (Status, Id)
                       );
                       """
                    : $"""
                       CREATE TABLE IF NOT EXISTS {table} (
                           Id INTEGER PRIMARY KEY AUTOINCREMENT,
                           DeviceId TEXT NOT NULL,
                           InfoJson TEXT NOT NULL,
                           PicturePath TEXT NULL,
                           PictureBytes INTEGER NOT NULL DEFAULT 0,
                           Status TEXT NOT NULL,
                           Attempts INTEGER NOT NULL DEFAULT 0,
                           ErrorMessage TEXT NULL,
                           ResultPicturePath TEXT NULL,
                           EventsJson TEXT NULL,
                           ReceivedAt INTEGER NOT NULL,
                           DispatchedAt INTEGER NULL
                       );
                       CREATE INDEX IF NOT EXISTS IX_{table}_Status_Id ON {table} (Status, Id);
                       """;

            await db.Database.ExecuteSqlRawAsync(ddl, ct);
            _logger.LogInformation("抓拍暂存表已就绪：{Table}（{Provider}）", table, _storeOptions.ResolveProvider());
        }

        /// <summary>写入一条待派发记录（回调线程调用，只做一次 INSERT）</summary>
        public async Task<long> AddAsync(SnapPendingEvent record, CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);

            db.SnapPendingEvents.Add(record);
            await db.SaveChangesAsync(ct);

            return record.Id;
        }

        /// <summary>取待派发记录（按 Id 升序，保证事件顺序）</summary>
        public async Task<List<SnapPendingEvent>> DequeueAsync(int batchSize, CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);

            return await db.SnapPendingEvents
                .AsNoTracking()
                .Where(e => e.Status == SnapPendingStatus.Pending)
                .OrderBy(e => e.Id)
                .Take(Math.Max(batchSize, 1))
                .ToListAsync(ct);
        }

        /// <summary>标记派发成功</summary>
        public async Task MarkDoneAsync(
            long id, string? resultPicturePath, string? eventsJson, CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            var record = await db.SnapPendingEvents.FirstOrDefaultAsync(e => e.Id == id, ct);

            if (record == null)
            {
                return;
            }

            record.Status = SnapPendingStatus.Done;
            record.ResultPicturePath = resultPicturePath;
            record.EventsJson = eventsJson;
            record.ErrorMessage = null;
            record.DispatchedAt = DateTimeOffset.Now;

            await db.SaveChangesAsync(ct);
        }

        /// <summary>记录一次派发失败；返回是否已超过最大尝试次数（true = 置 Failed 停止重试）</summary>
        public async Task<bool> MarkFailedAsync(
            long id, string error, int maxAttempts, CancellationToken ct = default)
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            var record = await db.SnapPendingEvents.FirstOrDefaultAsync(e => e.Id == id, ct);

            if (record == null)
            {
                return false;
            }

            record.Attempts++;
            record.ErrorMessage = error.Length > 2000 ? error[..2000] : error;

            bool exhausted = record.Attempts >= Math.Max(maxAttempts, 1);

            if (exhausted)
            {
                record.Status = SnapPendingStatus.Failed;
                record.DispatchedAt = DateTimeOffset.Now;
            }

            await db.SaveChangesAsync(ct);
            return exhausted;
        }

        /// <summary>清理已处理记录（保留期外的 Done / Failed 行）</summary>
        public async Task<int> CleanupAsync(int retainDays, CancellationToken ct = default)
        {
            if (retainDays <= 0)
            {
                return 0;
            }

            var threshold = DateTimeOffset.Now.AddDays(-retainDays);

            await using var db = await _factory.CreateDbContextAsync(ct);

            var expired = await db.SnapPendingEvents
                .Where(e => (e.Status == SnapPendingStatus.Done || e.Status == SnapPendingStatus.Failed) &&
                            e.ReceivedAt < threshold)
                .Take(2000)
                .ToListAsync(ct);

            if (expired.Count == 0)
            {
                return 0;
            }

            db.SnapPendingEvents.RemoveRange(expired);
            await db.SaveChangesAsync(ct);

            return expired.Count;
        }
    }
}
