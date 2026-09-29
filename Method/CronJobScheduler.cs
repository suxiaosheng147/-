using System.Collections.Concurrent;
using NCrontab; 

/// <summary>
/// 
/// </summary>
public class CronJobScheduler : IDisposable
{
    private readonly ConcurrentDictionary<string, JobEntry> _jobs = new();
    private readonly object _lock = new();
    /// <summary>
    /// 
    /// </summary>
    private class JobEntry
    {
        /// <summary>
        /// 
        /// </summary>
        public Timer Timer { get; set; }

        /// <summary>
        /// 
        /// </summary>
        public CrontabSchedule Schedule { get; set; }

        /// <summary>
        /// 
        /// </summary>
        public Func<CancellationToken, Task> Callback { get; set; }

        /// <summary>
        /// 
        /// </summary>
        public CancellationTokenSource Cts { get; set; } // 用于取消单个任务

        /// <summary>
        /// 
        /// </summary>
        public DateTime NextRun { get; set; }
    }

    public void AddJob(string cronExpression, Func<CancellationToken, Task> callback)
    {
        if (string.IsNullOrEmpty(cronExpression))
            throw new ArgumentException("Cron expression cannot be null or empty.", nameof(cronExpression));

        var schedule = CrontabSchedule.Parse(cronExpression, new CrontabSchedule.ParseOptions
        {
            IncludingSeconds = false // 默认不含秒，按需调整
        });

        var cts = new CancellationTokenSource();
        var entry = new JobEntry
        {
            Schedule = schedule,
            Callback = callback,
            Cts = cts,
            NextRun = DateTime.UtcNow // 占位，稍后计算
        };

        // 使用 AddOrUpdate 避免覆盖，若需覆盖可改为 AddOrUpdate 并替换旧 Timer
        var existing = _jobs.GetOrAdd(cronExpression, entry);
        if (existing != entry)
        {
            // 如果已存在，可以选择合并或替换，这里示例为更新回调
            existing.Callback = callback;
            existing.Schedule = schedule;
            // 取消旧定时器并重新调度
            existing.Timer?.Dispose();
            existing.Cts.Cancel();
            existing.Cts = cts;
        }

        // 初始化第一次调度
        ScheduleNextRun(entry);
    }

    private void ScheduleNextRun(JobEntry entry)
    {
        var now = DateTime.Now;
        var nextRun = entry.Schedule.GetNextOccurrence(now);
        var delay = nextRun - now;
        if (delay.TotalMilliseconds < 0)
            delay = TimeSpan.FromMilliseconds(100);

        entry.NextRun = nextRun;

        // 创建或修改 Timer
        if (entry.Timer == null)
        {
            entry.Timer = new Timer(async _ =>
            {
                await ExecuteJob(entry);
            }, null, delay, Timeout.InfiniteTimeSpan);
        }
        else
        {
            entry.Timer.Change(delay, Timeout.InfiniteTimeSpan);
        }

        Log($"任务 [{entry.Schedule}] 下次执行：{nextRun:yyyy-MM-dd HH:mm:ss} ");
    }

    private async Task ExecuteJob(JobEntry entry)
    {
        try
        {
            if (entry.Cts.Token.IsCancellationRequested)
                return;

            await entry.Callback(entry.Cts.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log($"任务执行异常：{ex.Message}");
        }
        finally
        {
            // 重新调度下一次（若未被取消）
            if (!entry.Cts.Token.IsCancellationRequested)
            {
                ScheduleNextRun(entry);
            }
        }
    }

    public void RemoveJob(string cronExpression)
    {
        if (_jobs.TryRemove(cronExpression, out var entry))
        {
            entry.Cts.Cancel();
            entry.Timer?.Dispose();
        }
    }

    public void StopAll()
    {
        foreach (var kv in _jobs)
        {
            kv.Value.Cts.Cancel();
            kv.Value.Timer?.Dispose();
        }
        _jobs.Clear();
    }

    public void Dispose()
    {
        StopAll();
    }

    private void Log(string message)
    {
        // 建议使用 ILogger 或线程安全的日志库
        Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}");
    }
}