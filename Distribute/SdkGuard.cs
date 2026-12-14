using System.Diagnostics;

namespace DaHuaMachineDocking.Distribute
{
    /// <summary>
    /// SDK 调用守卫 —— Distribute 层的最后一道防线。
    ///
    /// 上层（接口层 / 任务执行层 / 定时任务层）已用 DeviceManager.EnsureOnline 校验过设备在线；
    /// 这里再挡一次"登录句柄失效"（掉线回调会把 lLoginID 置回 IntPtr.Zero），
    /// 并统一记录 SDK 调用的异常与超长耗时。
    /// </summary>
    public static class SdkGuard
    {
        private static int _slowCallThresholdMs = 3000;

        /// <summary>
        /// 慢调用告警阈值（毫秒）；启动时由 <c>Dahua:DeviceOps:SlowCallThresholdMs</c> 设置。
        /// </summary>
        public static int SlowCallThresholdMs
        {
            get => Volatile.Read(ref _slowCallThresholdMs);
            set => Volatile.Write(ref _slowCallThresholdMs, Math.Max(value, 100));
        }

        /// <summary>按配置初始化（启动时调用一次）。</summary>
        public static void Configure(DahuaMachineDocking.WebApi.Options.DeviceOpsOptions options)
            => SlowCallThresholdMs = options.SlowCallThresholdMs;

        /// <summary>
        /// 校验登录句柄；无效时返回 false 并给出可直接回传的原因。
        /// </summary>
        public static bool EnsureLogin(IntPtr loginID, string operation, out string error)
        {
            if (loginID == IntPtr.Zero)
            {
                error = $"设备登录句柄无效，可能已掉线（{operation}）";
                LogHelper.Error($"[SdkGuard] {error}");
                return false;
            }

            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 句柄无效时直接抛出，由上层 try/catch 转成业务错误。
        /// 适合放在 Distribute 各方法入口 —— 一行即可覆盖该方法内的全部 SDK 调用。
        /// </summary>
        public static void ThrowIfInvalid(IntPtr loginID, string operation)
        {
            if (loginID == IntPtr.Zero)
            {
                string message = $"设备登录句柄无效，可能已掉线（{operation}）";
                LogHelper.Error($"[SdkGuard] {message}");
                throw new InvalidOperationException(message);
            }
        }

        /// <summary>
        /// 包一层 SDK 调用：句柄校验 + 异常捕获 + 耗时日志。
        /// 返回 <paramref name="fallback"/> 表示未能完成调用（句柄失效或抛出异常）。
        /// </summary>
        public static T Run<T>(IntPtr loginID, string operation, T fallback, Func<T> action)
        {
            if (!EnsureLogin(loginID, operation, out _))
                return fallback;

            var watch = Stopwatch.StartNew();
            try
            {
                T result = action();
                LogIfSlow(operation, watch);
                return result;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[SdkGuard] {operation} 异常（耗时 {watch.ElapsedMilliseconds}ms）：", ex);
                return fallback;
            }
        }

        /// <summary>
        /// 无返回值的 SDK 调用包装。
        /// </summary>
        public static bool Run(IntPtr loginID, string operation, Action action)
        {
            if (!EnsureLogin(loginID, operation, out _))
                return false;

            var watch = Stopwatch.StartNew();
            try
            {
                action();
                LogIfSlow(operation, watch);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[SdkGuard] {operation} 异常（耗时 {watch.ElapsedMilliseconds}ms）：", ex);
                return false;
            }
        }

        private static void LogIfSlow(string operation, Stopwatch watch)
        {
            long elapsed = watch.ElapsedMilliseconds;
            if (elapsed > SlowCallThresholdMs)
            {
                // 慢调用是性能信号，不是错误
                LogHelper.Warn($"[SdkGuard] {operation} 耗时较长：{elapsed}ms");
            }
        }
    }
}
