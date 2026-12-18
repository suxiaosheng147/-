using DahuaMachineDocking.WebApi.Data.EventStore;
using DahuaMachineDocking.Sdk.DeviceOps;
using DahuaMachineDocking.WebApi.Models.EventStore;
using System.Text.Json;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 事件信封：在队列里传递的中间形态（不依赖 EF 实体，便于落 Spool / 发 MSMQ / RabbitMQ）。
    ///
    /// <para>
    /// <see cref="ForwardPayload"/> 保存转发给下游的
    /// <c>Events</c> JSON 原文，转发时直接取用，保证下游报文格式完全不变。
    /// </para>
    /// </summary>
    public sealed class AcsEventEnvelope
    {
        /// <summary>设备标识（大华设备 SN / 平台机器编号）。</summary>
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>来源：Sdk / Reconcile / Manual。</summary>
        public string Source { get; set; } = AcsEventRecordFactory.SourceSdk;

        /// <summary>业务事件编号（= 下游 <c>eventId</c>）。</summary>
        public string? EventSerialNo { get; set; }

        /// <summary>业务事件类型码（196893 / 198914）。</summary>
        public string? EventType { get; set; }

        /// <summary>平台协议字段：下游事件的 <c>major</c>（门禁固定 5 / 报警 1，详见 <see cref="AcsEventRecord.Major"/>），同时入库</summary>
        public int? Major { get; set; } = 5;

        /// <summary>次类型，同时入库：门禁事件取大华 <c>emOpenMethod</c> 原值（16 人脸 / 2 刷卡 …），报警事件取设备报警类型码</summary>
        public int? Minor { get; set; }

        /// <summary>平台协议字段：人员类型（1/2/3），仅用于转发报文与去重键，不入库</summary>
        public int? UserType { get; set; }

        /// <summary>平台协议字段：人员编号，仅用于转发报文与去重键，不入库</summary>
        public string? EmployeeNo { get; set; }

        /// <summary>卡号（设备上报的 16 进制原文）</summary>
        public string? CardNo { get; set; }

        /// <summary>平台协议字段：人员姓名，仅用于转发报文，不入库</summary>
        public string? PersonName { get; set; }

        /// <summary>平台协议字段：门号，仅用于转发报文，不入库</summary>
        public int? DoorNo { get; set; }

        /// <summary>平台协议字段：认证方式（face / card / …），仅用于转发报文，不入库</summary>
        public string? VerifyMode { get; set; }

        /// <summary>平台协议字段：是否门禁事件（本服务只处理门禁事件），不入库</summary>
        public bool IsAccessControl { get; set; } = true;

        /// <summary>
        /// 设备刷卡/认证结果（<c>bStatus</c>）：<c>true</c> 成功、<c>false</c> 失败、<c>null</c> 未知（对账/手工补录通道）
        /// <para>
        /// 用于转发判定：只有成功事件才推送给下游，失败事件照常入库供查询
        /// </para>
        /// </summary>
        public bool? Result { get; set; }

        /// <summary>
        /// 开门操作码（大华 <c>nErrorCode</c>，失败原因；0 = 没有错误）。
        /// <para>
        /// SDK 通道由 <see cref="Raw"/> 带进入库实体；对账通道没有 Raw，
        /// 由 <see cref="FromEvents"/> 从报文 <c>ExtEventErrorCode</c> 取到这里，供 <see cref="ToRecord"/> 落库
        /// </para>
        /// </summary>
        public int? ErrorCode { get; set; }

        /// <summary>
        /// 开门方式（大华 <c>emOpenMethod</c> / <c>EM_ACCESS_DOOROPEN_METHOD</c>），对账/手工补录通道为 null
        /// <para>
        /// 转发白名单按它判定（见 <c>AlarmForward:OpenMethods</c>）；为 null 时按 <see cref="Minor"/> 兜底
        /// </para>
        /// </summary>
        public int? OpenMethod { get; set; }

        /// <summary>大华设备原始事件快照（实时回调有，用于入库时写大华字段；对账/手工补录为 null）</summary>
        public SnapEventRawInfo? Raw { get; set; }

        /// <summary>报文格式。</summary>
        public string PayloadFormat { get; set; } = "json";

        /// <summary>
        /// 报文原文（排障 / 对账用）。
        /// <para>
        /// SDK 实时通道 = <c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> 结构体快照 JSON（见 <see cref="SnapEventRawInfo"/>）；
        /// 对账通道 = 设备查询返回的记录结构体 JSON；手工补录 = 请求报文。
        /// </para>
        /// </summary>
        public string? Payload { get; set; }

        /// <summary>报文长度（字节）。</summary>
        public int PayloadBytes { get; set; }

        /// <summary>报文是否被截断。</summary>
        public bool PayloadTruncated { get; set; }

        /// <summary>平台落盘的抓拍图文件名（不含路径）。</summary>
        public string? PictureFileName { get; set; }

        /// <summary>图片外链（设备图片服务器地址）。</summary>
        public string? PictureUrl { get; set; }

        /// <summary>转发给下游的 <c>Events</c> JSON 原文。</summary>
        public string? ForwardPayload { get; set; }

        /// <summary>事件时间（设备墙钟，已修正到现场时区）。</summary>
        public DateTimeOffset EventTime { get; set; } = DateTimeOffset.Now;

        /// <summary>平台接收时间。</summary>
        public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.Now;

        /// <summary>入队时间。</summary>
        public DateTimeOffset EnqueuedAt { get; set; } = DateTimeOffset.Now;

        /// <summary>投递次数。</summary>
        public int DeliveryAttempts { get; set; } = 1;

        /// <summary>队列后端（消费端回填）。</summary>
        public string? QueueProvider { get; set; }

        /// <summary>队列消息标识（消费端回填）。</summary>
        public string? QueueMessageId { get; set; }

        /// <summary>去重键覆盖（手工补录 <c>force=true</c> 时用来允许重复行）。</summary>
        public string? DedupKeyOverride { get; set; }

        /// <summary>去重键（不含门号：对账通道拿不到门号，必须跨通道一致）。</summary>
        public string DedupKey => string.IsNullOrWhiteSpace(DedupKeyOverride)
            ? AcsEventRecordFactory.BuildDedupKey(DeviceId, UserType, EmployeeNo, CardNo, EventTime)
            : DedupKeyOverride!;

        /// <summary>去重哈希。</summary>
        public string DedupHash => AcsEventStore.ComputeDedupHash(DedupKey);

        /// <summary>转成入库实体（大华原始字段来自 <see cref="Raw"/>，平台通道为 null 时留空）。</summary>
        public AcsEventRecord ToRecord()
        {
            var raw = Raw;

            // 门禁事件（Major=5）的次类型随结果语义变化：
            //   成功（bStatus=true）→ 开门方式 emOpenMethod；失败（bStatus=false）→ 开门操作码 nErrorCode。
            // 开门方式取值优先级：设备原始快照 → 信封字段 → Minor（FromEvents 已把按 eventType 推断值放这里）。
            // 报警等其它主类型的 Minor 由调用方自带（报警=设备报警类型码），不在这里改写。
            var status = raw?.Status ?? Result ?? false;
            var openMethodValue = raw?.OpenMethod ?? OpenMethod ?? Minor ?? 0;
            var errorCodeValue = raw?.ErrorCode ?? ErrorCode ?? 0;
            var major = Major ?? 0;
            var minor = major == 5
                ? (status ? openMethodValue : errorCodeValue)
                : (Minor ?? 0);

            return new AcsEventRecord
            {
                DedupKey = DedupKey,
                DedupHash = DedupHash,
                DeviceId = DeviceId,
                Source = Source,

                // 大华设备原始字段
                ChannelId = raw?.ChannelId ?? 0,
                ChannelName = raw?.ChannelName,
                Pts = raw?.Pts ?? 0,
                UtcTime = ParseUtcClock(raw?.UtcTime),
                RealUtcTime = ParseUtcClock(raw?.RealUtcTime),
                DeviceEventId = raw?.DeviceEventId ?? 0,
                Direction = raw?.EventType ?? 0,
                Status = status,
                CardType = raw?.CardType ?? 0,
                OpenMethod = openMethodValue,
                CardNo = raw?.CardNo ?? CardNo,
                ReaderId = raw?.ReaderId,
                UserId = raw?.UserId,
                SnapUrl = raw?.SnapUrl,
                ErrorCode = errorCodeValue,
                PunchingRecNo = raw?.PunchingRecNo ?? 0,
                PictureCount = raw?.PictureCount ?? 0,
                ImageIndex = raw?.ImageIndex ?? 0,
                SnapFlagMask = raw?.SnapFlagMask ?? 0,
                AttendanceState = raw?.AttendanceState ?? 0,

                // 平台运营字段
                Major = major,
                Minor = minor,
                EventSerialNo = EventSerialNo,
                EventType = EventType,
                PayloadFormat = PayloadFormat,
                Payload = Payload,
                PayloadBytes = PayloadBytes,
                PayloadTruncated = PayloadTruncated,
                PictureFileNames = string.IsNullOrWhiteSpace(PictureFileName)
                    ? null
                    : JsonSerializer.Serialize(new[] { PictureFileName }),
                PictureUrl = PictureUrl,
                ForwardPayload = ForwardPayload,
                QueueProvider = QueueProvider,
                QueueMessageId = QueueMessageId,
                DeliveryAttempts = DeliveryAttempts,
                EventTime = EventTime,
                ReceivedAt = ReceivedAt,
                EnqueuedAt = EnqueuedAt,
                StoredAt = DateTimeOffset.UtcNow,
            };
        }

        /// <summary>把设备墙钟字符串（UTC 口径）解析成带 +00:00 偏移的时间</summary>
        private static DateTimeOffset? ParseUtcClock(string? text)
            => DateTime.TryParse(text, out var parsed)
                ? new DateTimeOffset(DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified), TimeSpan.Zero)
                : null;

        /// <summary>按手工补录请求构造信封（字段按大华）</summary>
        public static AcsEventEnvelope FromManual(AcsManualEventRequest request)
        {
            var eventTime = request.EventTime ?? DateTimeOffset.Now;
            var deviceId = (request.DeviceId ?? string.Empty).Trim();
            var userId = string.IsNullOrWhiteSpace(request.UserId) ? null : request.UserId.Trim();
            var cardNo = string.IsNullOrWhiteSpace(request.CardNo) ? null : request.CardNo.Trim();
            int openMethod = request.OpenMethod ?? 0;

            var payload = request.Payload;
            if (string.IsNullOrWhiteSpace(payload))
            {
                payload = JsonSerializer.Serialize(new
                {
                    source = AcsEventRecordFactory.SourceManual,
                    deviceId,
                    eventTime,
                    userId,
                    cardNo,
                    channelId = request.ChannelId,
                    openMethod,
                    status = request.Status,
                    errorCode = request.ErrorCode,
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }

            var bytes = System.Text.Encoding.UTF8.GetByteCount(payload);
            var baseKey = AcsEventRecordFactory.BuildDedupKey(deviceId, null, userId, cardNo, eventTime);

            return new AcsEventEnvelope
            {
                DeviceId = deviceId,
                Source = AcsEventRecordFactory.SourceManual,
                // force=true：允许写重复行（排障 / 补录历史用），把随机后缀混进去重键
                DedupKeyOverride = request.Force ? $"{baseKey}:force:{Guid.NewGuid():N}" : null,
                EventSerialNo = AcsEventRecordFactory.BuildEventSerialNo(deviceId, null, userId, eventTime),
                EventType = request.EventType,
                Major = request.Major ?? 5,
                // 次类型同 FromEvents：直接取大华开门方式原值，缺省按人脸→16、其余→2
                Minor = request.Minor ?? (AccessControlOpenMethods.IsFace(openMethod) ? 16 : 2),
                OpenMethod = openMethod == 0 ? null : openMethod,
                Result = request.Status,
                Raw = new SnapEventRawInfo
                {
                    DeviceId = deviceId,
                    ChannelId = request.ChannelId ?? 0,
                    Status = request.Status ?? false,
                    OpenMethod = openMethod,
                    CardNo = cardNo ?? string.Empty,
                    UserId = userId ?? string.Empty,
                    ErrorCode = request.ErrorCode ?? 0,
                    LocalTime = eventTime.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                },
                Payload = payload,
                PayloadBytes = bytes,
                PictureFileName = string.IsNullOrWhiteSpace(request.PictureFileName)
                    ? null
                    : request.PictureFileName!.Trim(),
                ForwardPayload = string.IsNullOrWhiteSpace(request.ForwardPayload)
                    ? null
                    : request.ForwardPayload,
                EventTime = eventTime,
            };
        }

        /// <summary>
        /// 按设备侧 <c>Events</c> 报文构造信封（实时回调与历史对账共用）。
        /// <para>
        /// 字段全部来自现有 <c>Events</c>/<c>ExtData</c>，不额外读取设备结构体，
        /// 因此 SDK 回调与对账两条通道产生的去重键一致。
        /// </para>
        /// </summary>
        /// <param name="events">设备事件报文</param>
        /// <param name="source">来源标识</param>
        /// <param name="raw">大华设备原始事件快照（实时回调有，对账/手工补录为 null）</param>
        /// <param name="payload">
        /// 原始报文（对账通道 = 设备查询返回的记录 JSON）。
        /// 为 null 且有 <paramref name="raw"/> 时取结构体快照 JSON
        /// </param>
        public static AcsEventEnvelope FromEvents(
            Events events,
            string source,
            SnapEventRawInfo? raw = null,
            string? payload = null)
        {
            var data = events.data;

            // data.Time 在各通道写入前已用 DeviceTime.ToLocal 转成本地时间，
            // 这里不能再走 ParseDeviceTime（那会再加一次偏移，库里的 EventTime 会多 8 小时）
            var eventTime = DeviceTime.ParseLocalText(data?.Time) ?? DateTimeOffset.Now;

            var deviceId = (events.srcParentIndex ?? events.srcName ?? string.Empty).Trim();
            var employeeNo = string.IsNullOrWhiteSpace(data?.ExtEventPersonNo) ? null : data!.ExtEventPersonNo.Trim();
            var cardNo = string.IsNullOrWhiteSpace(data?.ExtEventCardNo) ? null : data!.ExtEventCardNo.Trim();
            var picturePath = data?.ExtEventPicture;

            // 认证方式按大华设备上报的开门方式（emOpenMethod）判定；
            // 对账 / 手工补录通道没有该字段，退回按 eventType 推断（与改造前一致）
            var openMethod = data?.ExtEventOpenMethod ?? 0;

            var isFace = openMethod != 0
                ? AccessControlOpenMethods.IsFace(openMethod)
                : string.Equals(events.eventType, "196893", StringComparison.Ordinal);

            var verifyMode = openMethod != 0
                ? AccessControlOpenMethods.ToVerifyMode(openMethod)
                : (isFace ? "face" : "card");

            // 次类型（门禁事件）= 大华 emOpenMethod 原值：16 人脸 / 2 刷卡 / 1 密码 / 7 指纹 /
            // 15 二维码 / 18 人脸+身份证 … 直接反映细粒度开门方式，取值表见 AccessControlOpenMethods。
            // 认证方式拿不到的通道（eventType 兜底）按 196893→16 人脸、其余→2 刷卡。
            // 失败语义由 Result/ErrorCode 表达，不在这里体现。
            int minor = openMethod != 0
                ? openMethod
                : (string.Equals(events.eventType, "196893", StringComparison.Ordinal) ? 16 : 2);

            // 原始报文：调用方给了就用（对账通道 = 设备查询返回的记录结构体 JSON），
            // 否则取回调时的设备结构体快照（SDK 实时通道）
            payload ??= raw == null ? null : AcsEventRecordFactory.SerializeRaw(raw);

            return new AcsEventEnvelope
            {
                DeviceId = deviceId,
                Source = source,
                EventSerialNo = events.eventId,
                EventType = events.eventType,
                // 门禁事件主类型固定为 5：本映射服务于 OnAnalyzerData 实时回调与历史对账门禁刷卡，
                // 两者都是门禁事件（报警记录走 ToAlarmEnvelope，Major=1，不经这里）
                Major = 5,
                Minor = minor,
                OpenMethod = openMethod == 0 ? null : openMethod,
                UserType = data?.UserType,
                EmployeeNo = employeeNo,
                CardNo = cardNo,
                DoorNo = null,
                VerifyMode = verifyMode,
                Result = data?.ExtEventResult,
                ErrorCode = data?.ExtEventErrorCode,
                Raw = raw,
                PictureFileName = string.IsNullOrWhiteSpace(picturePath) ? null : Path.GetFileName(picturePath),
                PictureUrl = data?.ExtEventPictureURL,
                Payload = payload,
                PayloadFormat = "json",
                PayloadBytes = payload == null ? 0 : System.Text.Encoding.UTF8.GetByteCount(payload),
                ForwardPayload = JsonHepler.ToJson(events),
                EventTime = eventTime,
                ReceivedAt = DateTimeOffset.Now,
                EnqueuedAt = DateTimeOffset.Now,
            };
        }

        /// <summary>
        /// 对账通道：直接从设备查询原始记录（<see cref="DoorRecordRawInfo"/>）构造信封，
        /// 不依赖预先组装的 <c>Events</c> 报文——取数层只返回原始结构体，是否转发由消费端转发服务按开门方式判定。
        /// <para>
        /// 去重键 / eventId 规则与 <see cref="OnAnalyzerData"/> 实时回调一致：
        /// <c>{设备}:{人员}:{卡号}:{时间}</c>，人员编号从 UserID 前缀解析（10/20/30 → 1/2/3）。
        /// </para>
        /// </summary>
        public static AcsEventEnvelope FromCardRecord(
            DahuaMachineDocking.Sdk.Distribute.DoorRecordRawInfo raw,
            string source)
        {
            var deviceId = (raw.DeviceSn ?? string.Empty).Trim();
            var employeeNo = string.IsNullOrWhiteSpace(raw.EmployeeNo) ? null : raw.EmployeeNo.Trim();
            var cardNo = string.IsNullOrWhiteSpace(raw.CardNo) ? null : raw.CardNo.Trim();
            var openMethod = raw.OpenMethod;

            // 事件时间：取数层已用 DeviceTime.ToLocal 转成本地时间，这里不再加偏移
            var eventTime = raw.EventTime.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(raw.EventTime.Value, DateTimeKind.Unspecified), DeviceTime.Offset)
                : DateTimeOffset.Now;

            var eventSerialNo = $"{deviceId}_{raw.UserType}_{employeeNo ?? string.Empty}_{eventTime:yyyyMMddHHmmss}";
            // 平台业务码：人脸类 → 196893，其余 → 198914（与实时回调一致）
            var eventType = AccessControlOpenMethods.IsFace(openMethod) ? "196893" : "198914";

            // 原始报文 = 设备查询记录快照（与实时回调的 Payload 口径一致）
            var snapRaw = raw.ToSnapRaw();
            var payload = AcsEventRecordFactory.SerializeRaw(snapRaw);

            // 转发报文：按平台上报格式组装（消费端据此判定是否转发，失败事件由转发服务按 Result 拦掉）
            var forwardEvents = raw.BuildEvents(deviceId);
            var forwardPayload = JsonHepler.ToJson(forwardEvents);

            return new AcsEventEnvelope
            {
                DeviceId = deviceId,
                Source = source,
                EventSerialNo = eventSerialNo,
                EventType = eventType,
                Major = 5,
                Minor = openMethod,
                OpenMethod = openMethod == 0 ? null : openMethod,
                UserType = raw.UserType == 0 ? null : raw.UserType,
                EmployeeNo = employeeNo,
                CardNo = cardNo,
                VerifyMode = AccessControlOpenMethods.ToVerifyMode(openMethod),
                Result = raw.Status,
                ErrorCode = raw.ErrorCode,
                Raw = snapRaw,
                PictureFileName = string.IsNullOrWhiteSpace(raw.PicturePath) ? null : Path.GetFileName(raw.PicturePath),
                PictureUrl = raw.PictureUrl,
                Payload = payload,
                PayloadFormat = "json",
                PayloadBytes = System.Text.Encoding.UTF8.GetByteCount(payload),
                ForwardPayload = forwardPayload,
                EventTime = eventTime,
                ReceivedAt = DateTimeOffset.Now,
                EnqueuedAt = DateTimeOffset.Now,
            };
        }
    }
}
