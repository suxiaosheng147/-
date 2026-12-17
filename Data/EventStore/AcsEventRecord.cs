namespace DahuaMachineDocking.WebApi.Data.EventStore
{
    /// <summary>
    /// 已入库的一条门禁事件（EF Core 实体，落 <c>Dahua:EventStore</c> 指定的数据库）
    ///
    /// <para>
    /// 业务字段全部按<b>大华设备</b> <c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> 的原义命名
    /// （通道号 / 事件时间 / 事件 ID / 进出 / 刷卡结果 / 卡类型 / 开门方式 / 卡号 / 读卡器 / 用户 ID /
    /// 抓拍地址 / 开门操作码 / 刷卡记录号 / 抓图张数 / 图片序号 / 抓图标志 / 考勤状态）
    /// </para>
    /// <para>
    /// 幂等性由 <see cref="DedupHash"/> 上的唯一索引保证：同一条设备事件
    /// （<c>设备:人员:卡号:事件时间</c>）无论经过多少次重投、重放、对账补录，最终只落一行
    /// </para>
    /// </summary>
    public sealed class AcsEventRecord
    {
        /// <summary>自增主键</summary>
        public long Id { get; set; }

        /// <summary>去重键原文（便于排查为什么被判为重复）</summary>
        public string DedupKey { get; set; } = string.Empty;

        /// <summary>去重键的 SHA-256（十六进制），唯一索引列</summary>
        public string DedupHash { get; set; } = string.Empty;

        /// <summary>设备标识（大华设备 SN / 平台机器编号）</summary>
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>事件来源：Sdk（实时回调）/ Reconcile（历史对账）/ Manual（手工补录）</summary>
        public string Source { get; set; } = string.Empty;

        #region 大华设备原始字段（NET_DEV_EVENT_ACCESS_CTL_INFO）

        /// <summary>门通道号（<c>nChannelID</c>）</summary>
        public int ChannelId { get; set; }

        /// <summary>门禁名称（<c>szName</c>）</summary>
        public string? ChannelName { get; set; }

        /// <summary>设备时间戳，毫秒（<c>PTS</c>）</summary>
        public double Pts { get; set; }

        /// <summary>设备事件时间（<c>UTC</c>，设备墙钟 UTC 口径）</summary>
        public DateTimeOffset? UtcTime { get; set; }

        /// <summary>设备真实事件时间（<c>RealUTC</c>，设备墙钟 UTC 口径）</summary>
        public DateTimeOffset? RealUtcTime { get; set; }

        /// <summary>设备侧事件 ID（<c>nEventID</c>）</summary>
        public int DeviceEventId { get; set; }

        /// <summary>门禁事件类型（<c>emEventType</c>）：0 未知 / 1 进 / 2 出</summary>
        public int Direction { get; set; }

        /// <summary>刷卡结果（<c>bStatus</c>）：true 成功 / false 失败</summary>
        public bool Status { get; set; }

        /// <summary>卡类型（<c>emCardType</c>）</summary>
        public int CardType { get; set; }

        /// <summary>开门方式（<c>emOpenMethod</c>，<c>EM_ACCESS_DOOROPEN_METHOD</c>）</summary>
        public int OpenMethod { get; set; }

        /// <summary>卡号（<c>szCardNo</c>，设备上报的 16 进制原文）</summary>
        public string? CardNo { get; set; }

        /// <summary>门读卡器 ID（<c>szReaderID</c>）</summary>
        public string? ReaderId { get; set; }

        /// <summary>设备侧用户 ID（<c>szUserID</c>，形如 <c>10{id}-{设备SN}</c>）</summary>
        public string? UserId { get; set; }

        /// <summary>设备抓拍照片地址（<c>szSnapURL</c>）</summary>
        public string? SnapUrl { get; set; }

        /// <summary>开门操作码（<c>nErrorCode</c>，0 = 没有错误）</summary>
        public int ErrorCode { get; set; }

        /// <summary>刷卡记录集里的记录编号（<c>nPunchingRecNo</c>）</summary>
        public int PunchingRecNo { get; set; }

        /// <summary>抓图张数（<c>nNumbers</c>）</summary>
        public int PictureCount { get; set; }

        /// <summary>图片序号（<c>byImageIndex</c>，同一秒多张图时从 0 开始）</summary>
        public int ImageIndex { get; set; }

        /// <summary>抓图标志位（<c>dwSnapFlagMask</c>）</summary>
        public long SnapFlagMask { get; set; }

        /// <summary>考勤状态（<c>emAttendanceState</c>）</summary>
        public int AttendanceState { get; set; }

        #endregion

        #region 平台运营字段（去重 / 图片 / 转发 / 队列）

        /// <summary>
        /// 事件主类型：1 报警 / 2 异常 / 3 操作 / 4 事件（报警主机）/ 5 门禁事件；0 表示未分类
        /// </summary>
        public int Major { get; set; }

        /// <summary>
        /// 事件次类型，含义由 <see cref="Major"/> 决定：
        /// <list type="bullet">
        /// <item>门禁事件（5）+ 成功（<see cref="Status"/>=true）：开门方式 <c>emOpenMethod</c>（16 人脸 / 2 刷卡 / 1 密码 …）；</item>
        /// <item>门禁事件（5）+ 失败（<see cref="Status"/>=false）：开门操作码 <c>nErrorCode</c>（0x10 未授权 / 0x61 人脸错误 …）；</item>
        /// <item>报警（1）：设备侧报警类型码；</item>
        /// <item>其它主类型：暂为 0。</item>
        /// </list>
        /// </summary>
        public int Minor { get; set; }

        /// <summary>业务事件编号（与下游平台看到的 <c>eventId</c> 一致）</summary>
        public string? EventSerialNo { get; set; }

        /// <summary>转发给下游的业务事件码（196893 人脸 / 198914 刷卡）</summary>
        public string? EventType { get; set; }

        /// <summary>报文格式：json / xml</summary>
        public string PayloadFormat { get; set; } = "json";

        /// <summary>报文原文（可用 <c>StorePayload=false</c> 关闭，或按 <c>MaxPayloadBytes</c> 截断）</summary>
        public string? Payload { get; set; }

        /// <summary>报文长度（字节）</summary>
        public int PayloadBytes { get; set; }

        /// <summary>报文是否被截断</summary>
        public bool PayloadTruncated { get; set; }

        /// <summary>抓拍图片文件名列表（JSON 数组文本）</summary>
        public string? PictureFileNames { get; set; }

        /// <summary>图片外链（设备图片服务器地址）</summary>
        public string? PictureUrl { get; set; }

        /// <summary>转发给下游平台的 <c>Events</c> JSON 原文</summary>
        public string? ForwardPayload { get; set; }

        /// <summary>队列后端（None / Msmq / RabbitMq）</summary>
        public string? QueueProvider { get; set; }

        /// <summary>队列消息标识</summary>
        public string? QueueMessageId { get; set; }

        /// <summary>投递次数（&gt;1 表示经过重投/重放）</summary>
        public int DeliveryAttempts { get; set; } = 1;

        /// <summary>事件时间（设备墙钟按现场时区换算后的本地时间）</summary>
        public DateTimeOffset EventTime { get; set; }

        /// <summary>平台接收时间</summary>
        public DateTimeOffset ReceivedAt { get; set; }

        /// <summary>入队时间</summary>
        public DateTimeOffset EnqueuedAt { get; set; }

        /// <summary>入库时间</summary>
        public DateTimeOffset StoredAt { get; set; }

        #endregion
    }
}
