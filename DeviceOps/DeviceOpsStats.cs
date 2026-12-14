using System.Collections.Concurrent;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备交互计数（进程内）：总量、失败量、按错误分类分布、慢调用 Top N。
    /// 由 <see cref="DeviceSession"/> 记录，<c>/api/system/sdk</c> 与 <c>/health</c> 读取。
    /// </summary>
    public sealed class DeviceOpsStats
    {
        private sealed class OperationStat
        {
            public long Count;
            public long Failed;
            public long MaxElapsedMs;
        }

        private readonly ConcurrentDictionary<string, OperationStat> _operations = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<DeviceErrorCode, long> _errors = new();

        private long _total;
        private long _failed;
        private long _slowCalls;

        /// <summary>累计调用次数。</summary>
        public long Total => Interlocked.Read(ref _total);

        /// <summary>累计失败次数。</summary>
        public long Failed => Interlocked.Read(ref _failed);

        /// <summary>慢调用次数（超过阈值）。</summary>
        public long SlowCalls => Interlocked.Read(ref _slowCalls);

        /// <summary>按错误分类的失败次数（只读快照，供 /metrics 使用）。</summary>
        public IReadOnlyDictionary<DeviceErrorCode, long> Errors
            => _errors.ToDictionary(pair => pair.Key, pair => pair.Value);

        /// <summary>记录一次调用。</summary>
        public void Record(string operation, bool success, DeviceErrorCode code, long elapsedMs, int slowThresholdMs)
        {
            Interlocked.Increment(ref _total);

            var stat = _operations.GetOrAdd(operation, _ => new OperationStat());
            Interlocked.Increment(ref stat.Count);

            if (!success)
            {
                Interlocked.Increment(ref _failed);
                Interlocked.Increment(ref stat.Failed);
                _errors.AddOrUpdate(code, 1, (_, current) => current + 1);
            }

            // 最大耗时（宽松并发：读-比-写，允许极小概率丢失一次更新）
            if (elapsedMs > Interlocked.Read(ref stat.MaxElapsedMs))
            {
                Interlocked.Exchange(ref stat.MaxElapsedMs, elapsedMs);
            }

            if (slowThresholdMs > 0 && elapsedMs > slowThresholdMs)
            {
                Interlocked.Increment(ref _slowCalls);
            }
        }

        /// <summary>生成对外快照。</summary>
        public object Snapshot(int slowTop = 5) => new
        {
            total = Interlocked.Read(ref _total),
            failed = Interlocked.Read(ref _failed),
            slowCalls = Interlocked.Read(ref _slowCalls),
            errors = _errors
                .OrderByDescending(pair => pair.Value)
                .Select(pair => new
                {
                    code = pair.Key.ToString(),
                    display = SdkErrorCatalog.Describe(pair.Key),
                    count = pair.Value,
                })
                .ToList(),
            slowOperations = _operations
                .Where(pair => pair.Value.MaxElapsedMs > 0)
                .OrderByDescending(pair => pair.Value.MaxElapsedMs)
                .Take(Math.Max(slowTop, 1))
                .Select(pair => new
                {
                    operation = pair.Key,
                    count = Interlocked.Read(ref pair.Value.Count),
                    failed = Interlocked.Read(ref pair.Value.Failed),
                    maxElapsedMs = Interlocked.Read(ref pair.Value.MaxElapsedMs),
                })
                .ToList(),
        };
    }
}
