namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 平台适配器配置：绑定 <c>Platform:KrSetting</c> 节；
    /// 节内缺失的键回退读取旧 <c>Settings</c> 节同名键（兼容存量部署）
    /// </summary>
    public sealed class KrSettingOptions
    {
        /// <summary>平台标识（默认 KrSetting）</summary>
        public string ProviderId { get; set; } = "KrSetting";

        /// <summary>每批从平台拉取的记录数</summary>
        public int RecordNumber { get; set; }

        /// <summary>平台鉴权密文（DES 加密）</summary>
        public string? WebCheckCode { get; set; }

        /// <summary>DES 解密密钥</summary>
        public string? WebCheckCodeKey { get; set; }

        /// <summary>解密后的明文（运行时生成）</summary>
        public string WebCheckCode1 { get; set; } = string.Empty;

        public string DoorUpdateDataUrl { get; set; } = string.Empty;
        public string UpdateInfoUrl { get; set; } = string.Empty;
        public string StudentUpdateDataUrl { get; set; } = string.Empty;
        public string ParentUpdateDataUrl { get; set; } = string.Empty;
        public string StaffUpdateDataUrl { get; set; } = string.Empty;
        public string ReturnInitUrl { get; set; } = string.Empty;
        public string ReturnDataUrl { get; set; } = string.Empty;
        public string ReturnErrorUrl { get; set; } = string.Empty;
        public string LeaveSyncDatas { get; set; } = string.Empty;
        public string LeaveResetSyncDatas { get; set; } = string.Empty;
        public string UpdateLeave { get; set; } = string.Empty;
        public string UpdateReset { get; set; } = string.Empty;
        public string SyncAcsEventUrl { get; set; } = string.Empty;
        public string SyncDoorData { get; set; } = string.Empty;
        public string SyncPersonData { get; set; } = string.Empty;
        public string PutInfoData { get; set; } = string.Empty;
        public string IsAuthRuleBindMachine { get; set; } = string.Empty;
        public string AuthRuleLeaveSyncDatasUrl { get; set; } = string.Empty;
        public string AuthRuleLeaveResetSyncDatasUrl { get; set; } = string.Empty;
        public string AuthRuleUpdateLeaveUrl { get; set; } = string.Empty;
        public string RemoteServiceConfigId { get; set; } = string.Empty;
        public string RemoteServiceConfigUrl { get; set; } = string.Empty;

        /// <summary>
        /// 从配置绑定：读取 <c>Platform:KrSetting</c> 节（唯一来源）
        /// </summary>
        public static KrSettingOptions Bind(IConfiguration configuration)
        {
            var options = configuration.GetSection("Platform:KrSetting").Get<KrSettingOptions>() ?? new KrSettingOptions();

            string? provider = configuration["Platform:Provider"];
            options.ProviderId = string.IsNullOrWhiteSpace(provider) ? "KrSetting" : provider!.Trim();

            if (options.RecordNumber <= 0)
            {
                options.RecordNumber = 50;
            }

            if (!string.IsNullOrWhiteSpace(options.WebCheckCode))
            {
                try
                {
                    string key = string.IsNullOrWhiteSpace(options.WebCheckCodeKey) ? "7ijn5tgb" : options.WebCheckCodeKey!;
                    options.WebCheckCode1 = Common.Decrypt(options.WebCheckCode!, key);
                }
                catch (Exception ex)
                {
                    LogHelper.Error("KrSetting WebCheckCode 解密失败：", ex);
                    options.WebCheckCode1 = options.WebCheckCode ?? string.Empty;
                }
            }

            return options;
        }
    }
}
