using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件库保留清理：按 <c>Dahua:EventStore:RetentionDays</c> 删除过期行，
    /// 扫描间隔取 <c>RetentionSweepHours</c>。
    ///
    /// <para>
    /// 对应 <see cref="AcsEventStore.DeleteOlderThanAsync"/>（改造前已实现但无人调用，配置形同虚设）。
    /// <c>RetentionDays&lt;=0</c> 表示永久保留，此时服务只打一行日志后退出。
    /// </para>
    /// </summary>
    public sealed class EventStoreRetentionService : BackgroundService
    {
        private readonly AcsEventStoreOptions _options;
        private readonly AcsEventStore _store;
        private readonly ILogger<EventStoreRetentionService> _logger;

        private long _runs;
        private long _deleted;
        private DateTimeOffset? _lastRunAt;

        public EventStoreRetentionService(
            AcsEventStoreOptions options,
            AcsEventStore store,
            ILogger<EventStoreRetentionService> logger)
        {
            _options = options;
            _store = store;
            _logger = logger;
        }

        /// <summary>保留策略是否生效。</summary>
        public bool IsEnabled => _options.Enabled && _options.RetentionDays > 0;

        /// <summary>已执行轮数。</summary>
        public long Runs => Interlocked.Read(ref _runs);

        /// <summary>累计删除行数。</summary>
        public long Deleted => Interlocked.Read(ref _deleted);

        /// <summary>最近一次执行时间。</summary>
        public DateTimeOffset? LastRunAt => _lastRunAt;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // 让出宿主启动流程（与其它后台服务一致）
            await Task.Yield();

            if (!IsEnabled)
            {
                LogHelper.Info($"事件库保留策略未启用（RetentionDays={_options.RetentionDays}，0 = 永久保留）");
                return;
            }

            var interval = TimeSpan.FromHours(Math.Max(_options.RetentionSweepHours, 1));
            LogHelper.Info($"事件库保留策略已启用：保留 {_options.RetentionDays} 天，每 {interval.TotalHours:0} 小时清理一次");

            while (!stoppingToken.IsCancellationRequested)
            {
                await SweepAsync(stoppingToken);

                try
                {
                    await Task.Delay(interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task SweepAsync(CancellationToken ct)
        {
            try
            {
                var threshold = DateTimeOffset.Now.AddDays(-_options.RetentionDays);
                var deleted = await _store.DeleteOlderThanAsync(threshold, ct);

                Interlocked.Increment(ref _runs);
                _lastRunAt = DateTimeOffset.Now;

                if (deleted > 0)
                {
                    Interlocked.Add(ref _deleted, deleted);
                    LogHelper.Info($"事件库保留清理：删除 {deleted} 条（早于 {threshold:yyyy-MM-dd HH:mm}）");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "事件库保留清理失败（下一轮重试）");
            }
        }
    }
}
