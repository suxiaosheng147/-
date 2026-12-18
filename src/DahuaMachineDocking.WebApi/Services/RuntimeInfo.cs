namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 进程运行信息（供 <c>/health</c>、<c>/api/devices/sdk</c>、<c>/api/system/sdk</c> 使用）。
    ///
    /// 注意：<c>Environment.TickCount64</c> 是<b>系统</b>开机时长，不是进程运行时长，
    /// 所以这里在类型初始化时记一次启动时间。
    /// </summary>
    public static class RuntimeInfo
    {
        /// <summary>进程启动时间（首次访问本类型时记录）。</summary>
        public static DateTime StartedAt { get; } = DateTime.Now;

        /// <summary>进程已运行秒数。</summary>
        public static long UptimeSeconds => (long)Math.Max((DateTime.Now - StartedAt).TotalSeconds, 0);
    }
}
