using DahuaMachineDocking.Platform.Contracts;

namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 平台策略：设备侧用户 ID 前缀与人员批次节奏（KR 平台口径）。
    /// </summary>
    public sealed class KrPlatformPolicy : IPlatformPolicy
    {
        /// <summary>KR 每批人员同步后的固定等待（原 SortOperationAsync 的类别间隔，不可取消）。</summary>
        public TimeSpan PersonBatchDelay => TimeSpan.FromSeconds(5);

        /// <summary>KR 人员类型（01/02/03）→ 设备用户 ID 前缀（10/20/30），未知类型返回空串。</summary>
        public string TryToDeviceUserPrefix(string? personType) => personType?.Trim() switch
        {
            "01" => "10",
            "02" => "20",
            "03" => "30",
            _ => string.Empty,
        };
    }
}
