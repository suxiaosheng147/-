namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>
    /// 平台策略：平台相关但被通用编排 / 执行器复用的规则（设备用户 ID 前缀、批次节奏）。
    /// 各平台适配器按自己的口径实现，通用层不再引用具体平台类型。
    /// </summary>
    public interface IPlatformPolicy
    {
        /// <summary>人员类型 → 设备侧用户 ID 前缀（如 KR：01→10 / 02→20 / 03→30，未知类型返回空串）。</summary>
        string TryToDeviceUserPrefix(string? personType);

        /// <summary>人员每批同步完成后的等待时长（如 KR 为 5 秒；Zero 表示不等待）。</summary>
        TimeSpan PersonBatchDelay { get; }
    }
}
