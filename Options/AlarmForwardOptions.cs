namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 报警转发配置（配置节 <c>AlarmForward</c>）
    ///
    /// <para>
    /// 决定"事件入库后转发哪些事件、投递到哪里"：
    /// <list type="bullet">
    /// <item><see cref="OpenMethods"/>：允许转发的开门方式（设备 <c>emOpenMethod</c> 码值），留空 = 不限制；</item>
    /// <item><see cref="RequirePictureForFace"/>：人脸类是否必须带抓拍图；</item>
    /// <item><see cref="Targets"/>：投递目标，可多个，MSMQ 与 HTTP 可混用。</item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>成败判定</b>：认证失败（设备 <c>bStatus=false</c>）的事件<b>只入库、不转发</b>，
    /// 由设备结果字段判定，与开门方式无关
    /// </para>
    /// <para>
    /// <b>兼容</b>：<see cref="Targets"/> 留空时沿用改造前的单目标行为
    /// （只投 <see cref="Targets"/>，留空则事件只入库、不外发），
    /// 因此升级后不配本节也不会改变现网表现
    /// </para>
    /// </summary>
    public sealed class AlarmForwardOptions
    {
        /// <summary>配置节名</summary>
        public const string SectionName = "AlarmForward";

        /// <summary>
        /// 转发总开关：不写 / 缺省 = 开启，配 <c>false</c> 整体关闭转发（事件照常入库）
        /// </summary>
        public bool? Enabled { get; set; }

        /// <summary>
        /// 允许转发的开门方式（大华 <c>EM_ACCESS_DOOROPEN_METHOD</c> 码值，见
        /// <c>Services/EventPipeline/AccessControlOpenMethods.cs</c>）
        /// <para>
        /// 常用值：<c>16</c> 人脸识别、<c>2</c> 刷卡、<c>1</c> 密码、<c>7</c> 指纹、<c>15</c> 二维码、<c>5</c> 远程、<c>6</c> 按钮；
        /// 含人脸的组合方式（18/19/23/25/26/27）按人脸处理。<b>留空 = 不限制（全部方式都转发）</b>，
        /// 与改造前的默认行为一致
        /// </para>
        /// </summary>
        public List<int>? OpenMethods { get; set; }

        /// <summary>人脸类开门方式是否必须带有效抓拍图才转发（默认 <c>true</c>）</summary>
        public bool RequirePictureForFace { get; set; } = true;

        /// <summary>
        /// 投递目标（可多个）。留空 = 事件只入库、不外发；
        /// 列表里 <c>Enabled=false</c> 的目标会被跳过
        /// </summary>
        public List<AlarmForwardTarget>? Targets { get; set; }

        /// <summary>总开关是否开启（缺省开启）</summary>
        public bool IsEnabled => Enabled ?? true;
    }

    /// <summary>转发目标类型</summary>
    public enum AlarmForwardTargetKind
    {
        /// <summary>Windows 消息队列（MSMQ），如 <c>.\Private$\haikangevent</c></summary>
        Msmq,

        /// <summary>HTTP 接口：把与 MSMQ 完全相同的 JSON 报文发过去，非 2xx 视为失败</summary>
        Http,
    }

    /// <summary>
    /// 单个转发目标（配置在 <c>AlarmForward:Targets</c> 列表里）
    /// <para>
    /// 简写也能用：不写 <see cref="Type"/> 时按地址判断 ——
    /// <c>http://</c> / <c>https://</c> 开头按 HTTP 投递，其它按 MSMQ 队列路径
    /// </para>
    /// </summary>
    public sealed class AlarmForwardTarget
    {
        /// <summary>目标名称（只用于日志排查，可留空）</summary>
        public string? Name { get; set; }

        /// <summary>目标类型：<c>Msmq</c> / <c>Http</c>。留空时按 <see cref="Address"/> 前缀自动判断</summary>
        public AlarmForwardTargetKind? Type { get; set; }

        /// <summary>MSMQ 队列路径（如 <c>.\Private$\haikangevent</c>）或 HTTP 地址</summary>
        public string Address { get; set; } = string.Empty;

        /// <summary>是否启用该目标（默认启用）</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>HTTP 请求方法（仅 Http），默认 <c>POST</c></summary>
        public string Method { get; set; } = "POST";

        /// <summary>HTTP 请求超时秒数（仅 Http），默认 5 秒</summary>
        public int TimeoutSeconds { get; set; } = 5;

        /// <summary>HTTP 请求体 Content-Type（仅 Http），默认 <c>application/json</c></summary>
        public string ContentType { get; set; } = "application/json";

        /// <summary>额外 HTTP 请求头（仅 Http），如 <c>{ "Authorization": "Bearer xxx" }</c></summary>
        public Dictionary<string, string>? Headers { get; set; }
    }
}
