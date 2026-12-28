namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>
    /// 平台定时任务 Cron 配置键的统一拼接口径：<c>Platform:{Provider}:Crontab:{Key}</c>。
    /// </summary>
    public static class PlatformCronKeys
    {
        /// <summary>设备信息同步定时器。</summary>
        public const string SyncDevices = "SyncDevices";

        /// <summary>队列模式平台回执。</summary>
        public const string PlatformReceipt = "PlatformReceipt";

        /// <summary>远程服务配置上报。</summary>
        public const string RemoteServiceConfig = "RemoteServiceConfig";

        /// <summary>拼出完整配置键。</summary>
        public static string For(string provider, string key)
            => $"Platform:{provider}:Crontab:{key}";
    }
}
