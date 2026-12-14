using DahuaMachineDocking.WebApi.Options;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Services.Queue
{
    /// <summary>
    /// 事件队列注册：按 <c>Dahua:EventQueue:Provider</c> 选择后端（None / Msmq / RabbitMq）。
    /// </summary>
    public static class EventQueueRegistration
    {
        /// <summary>注册队列后端与配置单例。</summary>
        public static IServiceCollection AddDahuaEventQueue(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<AcsEventQueueOptions>(configuration.GetSection(AcsEventQueueOptions.SectionName));

            // 业务服务直接消费配置对象（不是 IOptions<T>）
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<AcsEventQueueOptions>>().Value);

            services.AddSingleton<IEventQueue>(sp =>
            {
                var options = sp.GetRequiredService<AcsEventQueueOptions>();

                return options.ResolveProvider() switch
                {
                    AcsEventQueueProvider.Msmq => new MsmqEventQueue(
                        options,
                        sp.GetRequiredService<ILogger<MsmqEventQueue>>()),

                    AcsEventQueueProvider.RabbitMq => new RabbitMqEventQueue(
                        options,
                        sp.GetRequiredService<ILogger<RabbitMqEventQueue>>()),

                    _ => new InProcessEventQueue(options.QueueName, options.PendingBufferSize),
                };
            });

            return services;
        }
    }
}
