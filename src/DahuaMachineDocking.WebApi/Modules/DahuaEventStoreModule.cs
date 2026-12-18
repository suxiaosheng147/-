using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.EventPipeline;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 事件库模块：<c>AcsEvents</c> 表（Sqlite / MySql / SqlServer）+ 建表。
    ///
    /// <para>
    /// 只负责存储；生产/消费管道见 <see cref="DahuaEventQueueModule"/> 与
    /// <see cref="DahuaEventPipelineModule"/>。
    /// </para>
    /// </summary>
    public static class DahuaEventStoreModule
    {
        /// <summary>注册事件库（DbContext 工厂 + <see cref="AcsEventStore"/>）。</summary>
        public static IServiceCollection AddDahuaEventStore(this IServiceCollection services, IConfiguration configuration)
        {
            AcsEventStoreRegistration.AddDahuaEventStore(services, configuration);

            // 事件库保留清理（RetentionDays / RetentionSweepHours）
            services.AddHostedService<EventStoreRetentionService>();

            return services;
        }

        /// <summary>启动时准备事件库（首次运行自动建表；失败不阻塞宿主，查询接口返回 503）。</summary>
        public static async Task<WebApplication> EnsureDahuaEventStorageAsync(this WebApplication app)
        {
            var store = app.Services.GetRequiredService<AcsEventStore>();

            var ready = await store.EnsureCreatedAsync();

            if (!ready)
            {
                LogHelper.Error($"事件库未就绪：{store.SchemaError ?? "未知原因"}（事件查询接口将返回 503）");
            }

            return app;
        }
    }
}
