using DahuaMachineDocking.Repository.Repositories;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.Platform;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 异步下发任务模块：任务队列、执行器、消费者，以及启动时任务库建表。
    ///
    /// <para>
    /// 任务执行链路的设备侧实现（<c>DeviceTaskExecutor</c> → <c>Distribute/*</c>）保持原样，
    /// 数据库访问由仓储层 <see cref="IDeviceTaskRepository"/> 承担。
    /// </para>
    /// </summary>
    public static class DahuaTaskModule
    {
        /// <summary>注册任务队列、执行器与消费者。</summary>
        public static IServiceCollection AddDahuaTasks(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<DeviceTaskQueue>();
            services.AddSingleton<DeviceTaskExecutor>();

            // 队列模式参数；平台同步入队实现由 DahuaPlatformModule 注册（IPlatformSyncQueue）
            var queueModeOptions = configuration.GetSection(KrSettingQueueModeOptions.FullSectionName).Get<KrSettingQueueModeOptions>()
                                   ?? new KrSettingQueueModeOptions();

            services.Configure<KrSettingQueueModeOptions>(configuration.GetSection(KrSettingQueueModeOptions.FullSectionName));
            services.AddSingleton(queueModeOptions);

            // 平台层入队抽象：宿主实现（平台项目不引用任务队列/EF Core）
            services.AddSingleton<IPlatformTaskEnqueuer, PlatformTaskEnqueuer>();

            // 设备消息任务消费者（下发类接口入队后由它落地下发）
            services.AddHostedService<DeviceTaskWorker>();

            return services;
        }

        /// <summary>启动时准备任务库（首次运行自动建表；老库自动补新列）。</summary>
        public static async Task<WebApplication> EnsureDahuaTaskStorageAsync(this WebApplication app)
        {
            using var scope = app.Services.CreateScope();

            var repository = scope.ServiceProvider.GetRequiredService<IDeviceTaskRepository>();
            var options = scope.ServiceProvider.GetRequiredService<AcsTaskQueueOptions>();

            await repository.EnsureSchemaAsync();

            LogHelper.Info($"任务存储已就绪：{options.ResolveProvider()}");

            return app;
        }
    }
}
