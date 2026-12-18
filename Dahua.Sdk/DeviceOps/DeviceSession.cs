using DahuaMachineDocking.WebApi.Options;
using System.Collections.Concurrent;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 单台设备的交互会话：把"同一设备的 SDK 调用"串行化，并统一超时、异常与错误分类。
    ///
    /// <para>
    /// 设备句柄不缓存，每次调用都从设备池实时取（掉线后句柄会被置零，缓存会拿到失效句柄）。
    /// </para>
    /// <para>
    /// <b>超时说明</b>：SDK 调用是同步 P/Invoke，无法真正中断；
    /// 这里用"等待上限"实现——超时后调用方立即拿到 <see cref="DeviceErrorCode.Timeout"/>，
    /// 底层线程会自行结束（不再等待），不会阻塞其他设备。
    /// </para>
    /// </summary>
    public sealed class DeviceSession
    {
        private readonly Func<string, IntPtr> _loginIdProvider;
        private readonly Func<string, CancellationToken> _deviceTokenProvider;
        private readonly DeviceOpsStats _stats;
        private readonly DeviceOpsOptions _options;
        private readonly SemaphoreSlim _gate = new(1, 1);

        private int _consecutiveFailures;
        private volatile bool _degraded;

        public DeviceSession(
            string deviceSn,
            Func<string, IntPtr> loginIdProvider,
            Func<string, CancellationToken> deviceTokenProvider,
            DeviceOpsStats stats,
            DeviceOpsOptions options)
        {
            DeviceSn = deviceSn;
            _loginIdProvider = loginIdProvider;
            _deviceTokenProvider = deviceTokenProvider;
            _stats = stats;
            _options = options;
        }

        /// <summary>设备标识。</summary>
        public string DeviceSn { get; }

        /// <summary>登录句柄当前是否有效。</summary>
        public bool IsAlive => _loginIdProvider(DeviceSn) != IntPtr.Zero;

        /// <summary>会话是否已降级（连续可重试失败后快速失败，等待探活恢复）。</summary>
        public bool IsDegraded => _degraded;

        /// <summary>连续可重试失败次数。</summary>
        public int ConsecutiveFailures => Volatile.Read(ref _consecutiveFailures);

        /// <summary>标记健康（探活成功 / 调用成功）。</summary>
        public void MarkHealthy()
        {
            Interlocked.Exchange(ref _consecutiveFailures, 0);
            _degraded = false;
        }

        /// <summary>标记一次可重试失败；达到 <c>DegradedAfterFailures</c> 后降级。</summary>
        public void MarkDegraded()
        {
            var failures = Interlocked.Increment(ref _consecutiveFailures);

            if (failures >= Math.Max(_options.DegradedAfterFailures, 1))
            {
                _degraded = true;
            }
        }

        /// <summary>
        /// 在会话内执行一次 SDK 调用（串行 + 超时 + 异常归一）。
        /// </summary>
        /// <typeparam name="T">SDK 调用的返回类型。</typeparam>
        /// <param name="operation">操作名（日志与统计用）。</param>
        /// <param name="timeoutMs">等待上限（毫秒）。</param>
        /// <param name="action">实际 SDK 调用（入参为有效登录句柄）。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        public Task<DeviceResult<T>> ExecuteAsync<T>(
            string operation,
            int timeoutMs,
            Func<IntPtr, T> action,
            CancellationToken cancellationToken = default)
            => ExecuteCoreAsync(operation, timeoutMs, loginId => Task.FromResult(action(loginId)), cancellationToken);

        /// <summary>
        /// 在会话内执行一次<b>异步</b>设备调用（串行 + 超时 + 异常归一）。
        /// <para>
        /// 用于实现本身是 async 的设备操作（例如逐条下发人员），避免调用方在同步 lambda 里
        /// 用 <c>.GetAwaiter().GetResult()</c> 阻塞等待。
        /// </para>
        /// </summary>
        public Task<DeviceResult<T>> ExecuteAsync<T>(
            string operation,
            int timeoutMs,
            Func<IntPtr, Task<T>> action,
            CancellationToken cancellationToken = default)
            => ExecuteCoreAsync(operation, timeoutMs, action, cancellationToken);

        /// <summary>
        /// 在会话内执行一次<b>探活</b>调用（串行 + 超时）。
        /// <para>
        /// 与普通调用不同：不受"会话已降级"短路影响，也不改变会话健康状态，
        /// 由调用方（看门狗）根据结果决定是否 <see cref="MarkHealthy"/> / <see cref="MarkDegraded"/>。
        /// </para>
        /// </summary>
        public Task<DeviceResult<T>> ExecuteProbeAsync<T>(
            string operation,
            int timeoutMs,
            Func<IntPtr, T> action,
            CancellationToken cancellationToken = default)
            => ExecuteCoreAsync(operation, timeoutMs, loginId => Task.FromResult(action(loginId)), cancellationToken, probe: true);

        private async Task<DeviceResult<T>> ExecuteCoreAsync<T>(
            string operation,
            int timeoutMs,
            Func<IntPtr, Task<T>> action,
            CancellationToken cancellationToken,
            bool probe = false)
        {
            var timeout = Math.Max(timeoutMs, 100);
            System.Diagnostics.Stopwatch? watch = null;

            // 会话已降级：快速失败，避免每次调用都等满超时（探活不受此限制）
            if (!probe && _degraded)
            {
                _stats.Record(operation, false, DeviceErrorCode.Offline, 0, _options.SlowCallThresholdMs);
                return DeviceResult<T>.Fail(
                    DeviceErrorCode.Offline,
                    $"设备 {DeviceSn} 会话已降级（连续失败 {ConsecutiveFailures} 次），等待探活恢复",
                    operation);
            }

            // 并发闸门：等待上限内拿不到锁说明设备正被别的操作占用
            bool acquired;

            try
            {
                acquired = _options.SerializePerDevice
                    ? await _gate.WaitAsync(timeout, cancellationToken)
                    : true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }

            if (!acquired)
            {
                _stats.Record(operation, false, DeviceErrorCode.Busy, timeout, _options.SlowCallThresholdMs);
                return DeviceResult<T>.Fail(DeviceErrorCode.Busy, $"设备 {DeviceSn} 正忙（{operation} 等待超过 {timeout}ms）", operation);
            }

            try
            {
                var loginId = _loginIdProvider(DeviceSn);
                if (loginId == IntPtr.Zero)
                {
                    if (!probe)
                    {
                        MarkDegraded();
                    }
                    _stats.Record(operation, false, DeviceErrorCode.Offline, 0, _options.SlowCallThresholdMs);
                    return DeviceResult<T>.Fail(DeviceErrorCode.Offline, $"设备 {DeviceSn} 登录句柄无效（可能已掉线）", operation);
                }

                watch = System.Diagnostics.Stopwatch.StartNew();

                // 链接"应用停止"与"设备下线"两个取消源：设备掉线时进行中的调用快速退出
                var deviceToken = _deviceTokenProvider(DeviceSn);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deviceToken);

                var call = Task.Run(() => action(loginId), linked.Token);
                var completed = await Task.WhenAny(call, Task.Delay(timeout, linked.Token));

                if (completed != call)
                {
                    if (deviceToken.IsCancellationRequested)
                    {
                        _stats.Record(operation, false, DeviceErrorCode.Offline, watch.ElapsedMilliseconds, _options.SlowCallThresholdMs);
                        return DeviceResult<T>.Fail(
                            DeviceErrorCode.Offline,
                            $"设备 {DeviceSn} 已下线，{operation} 调用被取消",
                            operation);
                    }

                    if (!probe)
                    {
                        MarkDegraded();
                    }
                    _stats.Record(operation, false, DeviceErrorCode.Timeout, timeout, _options.SlowCallThresholdMs);
                    return DeviceResult<T>.Fail(DeviceErrorCode.Timeout, $"设备 {DeviceSn} 调用超时（{operation} > {timeout}ms）", operation);
                }

                var value = await call;
                watch.Stop();

                if (!probe)
                {
                    MarkHealthy();
                }
                _stats.Record(operation, true, DeviceErrorCode.None, watch.ElapsedMilliseconds, _options.SlowCallThresholdMs);

                return DeviceResult<T>.Ok(value);
            }
            catch (OperationCanceledException) when (_deviceTokenProvider(DeviceSn).IsCancellationRequested)
            {
                // 设备下线导致的取消：按可重试失败返回，不向上抛（避免任务异常中断）
                _stats.Record(operation, false, DeviceErrorCode.Offline, watch?.ElapsedMilliseconds ?? 0, _options.SlowCallThresholdMs);
                return DeviceResult<T>.Fail(DeviceErrorCode.Offline, $"设备 {DeviceSn} 已下线，{operation} 调用被取消", operation);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var code = SdkErrorCatalog.Classify(ex.Message);

                if (!probe && code is DeviceErrorCode.Offline or DeviceErrorCode.Timeout or DeviceErrorCode.Busy)
                {
                    MarkDegraded();
                }

                _stats.Record(operation, false, code, watch?.ElapsedMilliseconds ?? 0, _options.SlowCallThresholdMs);

                // 可重试失败（离线/超时/忙）只告警；设备拒绝/未知才记错误，避免真正的问题被淹没
                if (code is DeviceErrorCode.Offline or DeviceErrorCode.Timeout or DeviceErrorCode.Busy)
                {
                    LogHelper.Warn($"[DeviceOps] {DeviceSn} {operation} 可重试失败（{SdkErrorCatalog.Describe(code)}）：{ex.Message}");
                }
                else
                {
                    LogHelper.Error($"[DeviceOps] {DeviceSn} {operation} 异常：", ex);
                }

                return DeviceResult<T>.Fail(code, ex.Message, operation);
            }
            finally
            {
                if (_options.SerializePerDevice)
                {
                    _gate.Release();
                }
            }
        }
    }

    /// <summary>设备会话表（按设备 SN 复用同一个闸门）。</summary>
    public sealed class DeviceSessionRegistry
    {
        private readonly Func<string, IntPtr> _loginIdProvider;
        private readonly Func<string, CancellationToken> _deviceTokenProvider;
        private readonly DeviceOpsStats _stats;
        private readonly DeviceOpsOptions _options;
        private readonly ConcurrentDictionary<string, DeviceSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

        public DeviceSessionRegistry(
            Func<string, IntPtr> loginIdProvider,
            Func<string, CancellationToken> deviceTokenProvider,
            DeviceOpsStats stats,
            DeviceOpsOptions options)
        {
            _loginIdProvider = loginIdProvider;
            _deviceTokenProvider = deviceTokenProvider;
            _stats = stats;
            _options = options;
        }

        /// <summary>取（或创建）设备会话。</summary>
        public DeviceSession Get(string deviceSn)
            => _sessions.GetOrAdd(
                string.IsNullOrWhiteSpace(deviceSn) ? "-" : deviceSn.Trim(),
                sn => new DeviceSession(sn, _loginIdProvider, _deviceTokenProvider, _stats, _options));

        /// <summary>移除设备会话（设备下线时清理，避免字典无限增长）。</summary>
        public void Remove(string deviceSn)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
            {
                return;
            }

            _sessions.TryRemove(deviceSn.Trim(), out _);
        }
    }
}
