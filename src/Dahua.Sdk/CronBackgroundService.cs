using DahuaMachineDocking.Sdk.Method;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DahuaMachineDocking.Sdk
{
    /// <summary>
    /// Cron 定时任务基类：用 <see cref="CronJobScheduler"/> + NCrontab 按周期触发。
    /// 子类只需实现 <see cref="ExecuteOnceAsync"/>；同一任务上一轮未结束时会跳过本轮。
    /// </summary>
    public abstract class CronBackgroundService : BackgroundService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger _logger;
        private readonly string _cronConfigKey;
        private readonly string _jobName;
        private int _running;

        protected CronBackgroundService(
            IConfiguration configuration,
            ILogger logger,
            string cronConfigKey,
            string jobName)
        {
            _configuration = configuration;
            _logger = logger;
            _cronConfigKey = cronConfigKey;
            _jobName = jobName;
        }

        protected abstract Task ExecuteOnceAsync(CancellationToken cancellationToken);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            string? cron = _configuration[_cronConfigKey];
            if (string.IsNullOrWhiteSpace(cron))
            {
                LogHelper.Error($"{_jobName} 未配置 Cron 表达式（{_cronConfigKey}），定时任务未启动");
                return;
            }

            try
            {
                using var scheduler = new CronJobScheduler();
                scheduler.AddJob(cron, async ct => await SafeExecuteAsync(ct));
                LogHelper.Info($"{_jobName} 定时任务已启动，Cron：{cron}");
                _logger.LogInformation("{Job} 定时任务已启动，Cron：{Cron}", _jobName, cron);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // 应用停止
            }
            catch (Exception ex)
            {
                LogHelper.Error($"{_jobName} 定时任务异常：", ex);
            }
        }

        private async Task SafeExecuteAsync(CancellationToken cancellationToken)
        {
            // 同一任务上一轮未执行完时跳过本轮，避免叠加
            if (Interlocked.Exchange(ref _running, 1) == 1)
            {
                LogHelper.Info($"{_jobName} 上一轮尚未结束，跳过本轮");
                return;
            }

            try
            {
                await ExecuteOnceAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"{_jobName} 执行异常：", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        }
    }
}
