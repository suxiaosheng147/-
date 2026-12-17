using DahuaMachineDocking.WebApi.Data;
using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.PlatformSync;
using DahuaMachineDocking.WebApi.Services.Tasks;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 异步下发任务模块：任务库（Sqlite / MySql / SqlServer）、任务队列、执行器、消费者。
    ///
    /// <para>
    /// 任务执行链路的设备侧实现（<c>DeviceTaskExecutor</c> → <c>Distribute/*</c>）保持原样，
    /// 这里只负责装配、存储选型与老化表的补列。
    /// </para>
    /// </summary>
    public static class DahuaTaskModule
    {
        /// <summary>注册任务库、队列、执行器与消费者。</summary>
        public static IServiceCollection AddDahuaTasks(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddDahuaTaskStore(configuration);

            services.AddSingleton<DeviceTaskQueue>();
            services.AddSingleton<DeviceTaskExecutor>();

            // 队列模式：平台同步入队封装（SyncInformation / SyncAuthRuleInformation 走它入队）
            var queueModeOptions = configuration.GetSection(QueueModeOptions.SectionName).Get<QueueModeOptions>()
                                   ?? new QueueModeOptions();

            services.Configure<QueueModeOptions>(configuration.GetSection(QueueModeOptions.SectionName));
            services.AddSingleton(queueModeOptions);
            services.AddSingleton<PlatformSyncQueue>();

            // 设备消息任务消费者（下发类接口入队后由它落地下发）
            services.AddHostedService<DeviceTaskWorker>();

            return services;
        }

        /// <summary>启动时准备任务库（首次运行自动建表；老库自动补新列）。</summary>
        public static async Task<WebApplication> EnsureDahuaTaskStorageAsync(this WebApplication app)
        {
            using var scope = app.Services.CreateScope();

            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DeviceTaskDbContext>>();
            var options = scope.ServiceProvider.GetRequiredService<AcsTaskQueueOptions>();

            await using var db = await factory.CreateDbContextAsync();
            await db.Database.EnsureCreatedAsync();

            // EnsureCreated 只建表、不补列：升级前的老库需要补上 D 批次新增的列
            await AddMissingColumnsAsync(db);

            // 队列模式：把入队封装注入静态访问点（SyncInformation / SyncAuthRuleInformation 是静态类）
            PlatformSyncQueueProvider.Initialize(scope.ServiceProvider.GetRequiredService<PlatformSyncQueue>());

            // 门面收口：把 IDeviceOperations 注入静态访问点（SyncInformation / SyncAuthRuleInformation 是静态类）
            DeviceOperationsProvider.Initialize(scope.ServiceProvider.GetRequiredService<IDeviceOperations>());

            LogHelper.Info($"任务存储已就绪：{options.ResolveProvider()}");

            return app;
        }

        /// <summary>
        /// 老库补列（幂等）：列已存在时忽略异常。
        /// 语句按 provider 生成——SQL Server 不接受 ADD COLUMN 里的 COLUMN 关键字。
        /// </summary>
        private static async Task AddMissingColumnsAsync(DeviceTaskDbContext db)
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
                    await db.Database.ExecuteSqlRawAsync(sql);
                }
                catch
                {
                    // 列已存在（含刚建好的新库）—— 忽略
                }
            }
        }
    }
}
