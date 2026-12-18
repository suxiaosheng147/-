namespace ISUPSDK.NETCore.Model
{
    /// <summary>
    /// 设备运行时配置（设备连接 / 图片存储 / 校时）
    /// 平台相关配置已迁至 Platform 节，由各平台适配器自行绑定
    /// </summary>
    public class Settings
    {
        /// <summary>本机IP地址（设备主动注册监听，由 Dahua:Device 覆盖）</summary>
        public string ServerAddress { get; set; } = string.Empty;

        /// <summary>本机IP地址（历史字段，未使用）</summary>
        public string ServerAddressOutIP { get; set; } = string.Empty;

        /// <summary>本机公网IP地址（历史字段，未使用）</summary>
        public string ServerAddressOut { get; set; } = string.Empty;

        /// <summary>图片存储地址（完整路径，不能存在中文）</summary>
        public string PicturePath { get; set; } = string.Empty;

        /// <summary>注册服务器UDP端口</summary>
        public int InitPort { get; set; }

        /// <summary>设备登录用户名</summary>
        public string? DeviceUserName { get; set; }

        /// <summary>设备登录密码</summary>
        public string? DevicePassword { get; set; }

        /// <summary>设备管理员ID（全量初始化时使用）</summary>
        public string? DeviceAdminId { get; set; }

        /// <summary>设备管理员名称（全量初始化时使用）</summary>
        public string? DeviceAdminName { get; set; }

        /// <summary>设备管理员密码（全量初始化时使用）</summary>
        public string? DeviceAdminPwd { get; set; }

        /// <summary>NTP 服务器地址（定时对时使用）</summary>
        public string? NtpServer { get; set; }

        /// <summary>图片外链根地址（ip+端口）</summary>
        public string PictureUrl { get; set; } = string.Empty;
    }
}
