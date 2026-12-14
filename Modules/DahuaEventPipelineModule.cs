using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 事件管道模块：队列消费 → 幂等入库 → 转发下游，以及历史对账补漏。
    ///
    /// <para>
    /// 依赖事件库（<see cref="DahuaEventStoreModule"/>）与队列（<see cref="DahuaEventQueueModule"/>）。
    /// </para>
    /// </summary>
    public static class DahuaEventPipelineModule
    {
        /// <summary>注册消费者、转发与对账服务。</summary>
        public static IServiceCollection AddDahuaEventPipeline(this IServiceCollection services, IConfiguration configuration)
        {
            // 报警转发：配置化多目标（MSMQ / HTTP），Targets 留空则事件只入库、不外发
            services.AddHttpClient();
            services.Configure<AlarmForwardOptions>(configuration.GetSection(AlarmForwardOptions.SectionName));
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<AlarmForwardOptions>>().Value);
            services.AddSingleton<AlarmForwardDispatcher>();
            services.AddSingleton<AcsAlarmForwardService>();

            // 抓拍暂存派发：回调只落 info + 暂存图片，这里负责"落最终目录 → 组装 → 入队"
            services.AddSingleton<SnapEventDispatcher>();
            services.AddSingleton<SnapEventIngestService>();
            services.AddHostedService<SnapPendingWriteService>();
            services.AddHostedService<SnapPendingDispatchService>();

            // 队列 → 库 + 转发
            services.AddHostedService<AcsEventQueueConsumerService>();

            // 历史对账补漏（定时 + 手动触发）
            services.Configure<AcsEventReconcileOptions>(configuration.GetSection(AcsEventReconcileOptions.SectionName));
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<AcsEventReconcileOptions>>().Value);
            services.AddSingleton<AcsEventReconcileService>();
            services.AddHostedService(sp => sp.GetRequiredService<AcsEventReconcileService>());

            return services;
        }

        /// <summary>装配完成提示（队列就绪情况由后台服务打印）。</summary>
        public static WebApplication UseDahuaEvents(this WebApplication app)
        {
            var options = app.Services.GetRequiredService<AcsEventQueueOptions>();
            var store = app.Services.GetRequiredService<AcsEventStore>();

            LogHelper.Info($"事件管道已装配：库={store.ProviderName}，队列={options.ResolveProvider()}");

            return app;
        }
    }
}
