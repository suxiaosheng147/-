using DahuaMachineDocking.WebApi.Services.EventPipeline;
using DahuaMachineDocking.WebApi.Services.Queue;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 事件队列模块：队列后端（None / Msmq / RabbitMq）+ Spool 落盘 + 生产端投递。
    ///
    /// <para>
    /// 生产端只把事件信封投进队列；消费与转发见 <see cref="DahuaEventPipelineModule"/>。
    /// </para>
    /// </summary>
    public static class DahuaEventQueueModule
    {
        /// <summary>注册队列后端、落盘缓冲与投递服务。</summary>
        public static IServiceCollection AddDahuaEventQueue(this IServiceCollection services, IConfiguration configuration)
        {
            EventQueueRegistration.AddDahuaEventQueue(services, configuration);

            services.AddSingleton<AcsEventSpool>();
            services.AddSingleton<AcsEventPipelineStats>();
            services.AddSingleton<AcsEventPublisher>();

            // 生产端缓冲 → 队列
            services.AddHostedService<AcsEventPublishWorker>();

            // Spool 目录过期清理（队列长期不可用时的磁盘兜底）
            services.AddHostedService<SpoolCleanupService>();

            return services;
        }
    }
}
