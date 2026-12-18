namespace DahuaMachineDocking.WebApi.Services.Platform
{
    /// <summary>
    /// KR 平台规则（业务层）：平台人员类型 → 设备侧用户 ID 前缀。
    /// 这是 KR 平台口径，不属于设备底座。
    /// </summary>
    public static class KrPlatformPolicy
    {
        /// <summary>KR 人员类型（01/02/03）→ 设备用户 ID 前缀（10/20/30），未知类型返回空串。</summary>
        public static string TryToDeviceUserPrefix(string? personType) => personType?.Trim() switch
        {
            "01" => "10",
            "02" => "20",
            "03" => "30",
            _ => string.Empty,
        };
    }
}
