using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Platform.KrSetting.Jobs;
using DahuaMachineDocking.Repository;
using DahuaMachineDocking.Repository.Contexts;
using DahuaMachineDocking.Repository.Options;
using DahuaMachineDocking.Repository.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 平台适配器注册：KR 专属的选项、API 客户端、平台策略、回执库与定时任务。
    /// 新增平台时按同样方式提供独立 Module，由 <see cref="DahuaPlatformModule"/> 按 <c>Platform:Provider</c> 分派。
    /// </summary>
    public static class KrSettingPlatformModule
    {
        /// <summary>注册 KrSetting 平台适配器。</summary>
        public static IServiceCollection AddKrSettingPlatform(
            this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton(KrSettingOptions.Bind(configuration));

            var queueModeOptions = configuration
                .GetSection(KrSettingQueueModeOptions.FullSectionName)
                .Get<KrSettingQueueModeOptions>() ?? new KrSettingQueueModeOptions();
            services.AddSingleton(queueModeOptions);
            services.AddSingleton<IPlatformQueueMode>(sp => sp.GetRequiredService<KrSettingQueueModeOptions>());

            services.AddSingleton<KrPlatformApiClient>();
            services.AddSingleton<IPlatformIntegration, KrSettingPlatformIntegration>();
            services.AddSingleton<IPlatformPolicy, KrPlatformPolicy>();

            // KR 入队装饰：通用任务走宿主的 IPlatformTaskEnqueuer，KR 回执单独落回执库
            services.AddSingleton<KrPlatformTaskEnqueuer>();
            services.AddSingleton<IPlatformSyncQueue, KrPlatformSyncQueue>();

            // KR 回执库：独立 DbContext + 独立物理库（配置 Platform:KrSetting:ReceiptStore）
            var receiptOptions = configuration
                .GetSection(KrReceiptStoreOptions.SectionName)
                .Get<KrReceiptStoreOptions>() ?? new KrReceiptStoreOptions();
            services.AddSingleton(receiptOptions);
            services.AddDbContextFactory<KrReceiptDbContext>(builder =>
                RepositoryModule.ConfigureKrReceiptDb(builder, receiptOptions));
            services.AddSingleton<IKrPlatformReceiptRepository, KrPlatformReceiptRepository>();

            // 宿主运维契约适配（启动建表 / 回执失败重置）
            services.AddSingleton<KrPlatformReceiptMaintenance>();
            services.AddSingleton<IPlatformStorageInitializer>(sp => sp.GetRequiredService<KrPlatformReceiptMaintenance>());
            services.AddSingleton<IPlatformReceiptAdmin>(sp => sp.GetRequiredService<KrPlatformReceiptMaintenance>());

            if (queueModeOptions.Enabled)
            {
                services.AddHostedService<KrPlatformReceiptJob>();
            }

            return services;
        }
    }
}
