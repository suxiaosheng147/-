namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 底座纯设备模型：底座与业务层之间唯一的"在线设备"载体。
    ///
    /// <para>
    /// 只承载设备交互真正需要的字段：SN 作为设备池/会话/SDK 句柄的唯一键；
    /// admin 三件套用于 <c>InitAsync</c> 的 PostManager；Ip/Port/LinkTime 用于接口展示与日志。
    /// KR 平台机器业务字段（<c>im_machine</c>）不在此模型中，属于平台层。
    /// </para>
    /// </summary>
    public sealed class DeviceConnection
    {
        /// <summary>设备序列号（唯一键）</summary>
        public string MachineSN { get; set; } = string.Empty;

        /// <summary>IP（展示/日志用；SDK 登录走 Device 对象与句柄索引）</summary>
        public string Ip { get; set; } = string.Empty;

        /// <summary>端口（展示/日志用）</summary>
        public string Port { get; set; } = string.Empty;

        /// <summary>上线时间（展示用）</summary>
        public DateTime? LinkTime { get; set; }

        /// <summary>管理员用户 ID（InitAsync 的 PostManager 用）</summary>
        public string adminId { get; set; } = string.Empty;

        /// <summary>管理员名称（InitAsync 的 PostManager 用）</summary>
        public string adminName { get; set; } = string.Empty;

        /// <summary>管理员密码（InitAsync 的 PostManager 用）</summary>
        public string adminPwd { get; set; } = string.Empty;
    }
}
