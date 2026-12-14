using DaHuaMachineDocking;
using DaHuaMachineDocking.Distribute;
using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Models.EventStore;
using ISUPSDK.NETCore.Model;
using NetSDKCS;
using System.Globalization;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 暂存的事件结构体快照：只保留派发阶段需要的字段，可安全 JSON 序列化
    ///
    /// <para>
    /// <c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> 是 SDK 的 P/Invoke 结构体（public field、含嵌套结构），
    /// Newtonsoft 默认不序列化字段，所以这里转成属性模型；派发时再还原成 SDK 结构体，
    /// 保证"回调时看到的 <c>info</c>"与"派发时用的 <c>info</c>"是同一份数据
    /// </para>
    /// </summary>
    public sealed class SnapEventRawInfo
    {
        /// <summary>设备标识（MachineSN）</summary>
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>门通道号</summary>
        public int ChannelId { get; set; }

        /// <summary>门禁名称（<c>szName</c>）</summary>
        public string ChannelName { get; set; } = string.Empty;

        /// <summary>设备时间戳，毫秒（<c>PTS</c>）</summary>
        public double Pts { get; set; }

        /// <summary>刷卡/认证结果（SDK <c>bStatus</c>：true 成功 / false 失败）</summary>
        public bool Status { get; set; }

        /// <summary>门禁事件类型（<c>EM_ACCESS_CTL_EVENT_TYPE</c>）</summary>
        public int EventType { get; set; }

        /// <summary>卡类型（<c>EM_A_NET_ACCESSCTLCARD_TYPE</c>）</summary>
        public int CardType { get; set; }

        /// <summary>开门方式（<c>EM_ACCESS_DOOROPEN_METHOD</c>）</summary>
        public int OpenMethod { get; set; }

        /// <summary>卡号（设备上报的 16 进制原文）</summary>
        public string CardNo { get; set; } = string.Empty;

        /// <summary>人员 ID（已去掉 <c>-设备SN</c> 后缀）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>门读卡器 ID（<c>szReaderID</c>）</summary>
        public string ReaderId { get; set; } = string.Empty;

        /// <summary>设备抓拍照片地址（<c>szSnapURL</c>）</summary>
        public string SnapUrl { get; set; } = string.Empty;

        /// <summary>刷卡记录编号（<c>nPunchingRecNo</c>）</summary>
        public int PunchingRecNo { get; set; }

        /// <summary>抓图张数（<c>nNumbers</c>）</summary>
        public int PictureCount { get; set; }

        /// <summary>图片序号（<c>byImageIndex</c>）</summary>
        public int ImageIndex { get; set; }

        /// <summary>抓图标志位（<c>dwSnapFlagMask</c>）</summary>
        public long SnapFlagMask { get; set; }

        /// <summary>考勤状态（<c>emAttendanceState</c>）</summary>
        public int AttendanceState { get; set; }

        /// <summary>设备侧事件 ID（<c>nEventID</c>）</summary>
        public int DeviceEventId { get; set; }

        /// <summary>开门操作码（<c>nErrorCode</c>，配合 Status 使用；0 = 没有错误）</summary>
        public int ErrorCode { get; set; }

        /// <summary>设备 UTC 时间（<c>yyyy-MM-dd HH:mm:ss.fff</c>，用于还原 SDK 结构体）</summary>
        public string UtcTime { get; set; } = string.Empty;

        /// <summary>设备 RealUTC 时间（同格式，可为空）</summary>
        public string? RealUtcTime { get; set; }

        /// <summary>北京时间（设备 UTC + <c>Dahua:Time:TimeZone</c> 偏移，便于直接阅读）</summary>
        public string LocalTime { get; set; } = string.Empty;

        /// <summary>北京时间（RealUTC 口径，可为空）</summary>
        public string? RealLocalTime { get; set; }

        /// <summary>从 SDK 结构体提取快照</summary>
        public static SnapEventRawInfo From(string deviceId, NET_DEV_EVENT_ACCESS_CTL_INFO info) => new()
        {
            DeviceId = deviceId,
            ChannelId = info.nChannelID,
            ChannelName = info.szName ?? string.Empty,
            Pts = info.PTS,
            Status = info.bStatus,
            EventType = (int)info.emEventType,
            CardType = (int)info.emCardType,
            OpenMethod = (int)info.emOpenMethod,
            CardNo = info.szCardNo ?? string.Empty,
            UserId = info.szUserID ?? string.Empty,
            ReaderId = info.szReaderID ?? string.Empty,
            SnapUrl = info.szSnapURL ?? string.Empty,
            PunchingRecNo = info.nPunchingRecNo,
            PictureCount = info.nNumbers,
            ImageIndex = info.byImageIndex,
            SnapFlagMask = info.dwSnapFlagMask,
            AttendanceState = (int)info.emAttendanceState,
            DeviceEventId = info.nEventID,
            ErrorCode = info.nErrorCode,
            UtcTime = FormatNetTime(info.UTC),
            RealUtcTime = FormatNetTime(info.RealUTC),
            LocalTime = FormatLocalTime(info.UTC),
            RealLocalTime = FormatLocalTime(info.RealUTC),
        };

        /// <summary>还原成 SDK 结构体（派发阶段使用）</summary>
        public NET_DEV_EVENT_ACCESS_CTL_INFO ToSdkInfo() => new()
        {
            nChannelID = ChannelId,
            szName = ChannelName ?? string.Empty,
            PTS = Pts,
            bStatus = Status,
            emEventType = (EM_ACCESS_CTL_EVENT_TYPE)EventType,
            emCardType = (EM_A_NET_ACCESSCTLCARD_TYPE)CardType,
            emOpenMethod = (EM_ACCESS_DOOROPEN_METHOD)OpenMethod,
            szCardNo = CardNo ?? string.Empty,
            szUserID = UserId ?? string.Empty,
            szReaderID = ReaderId ?? string.Empty,
            szSnapURL = SnapUrl ?? string.Empty,
            nPunchingRecNo = PunchingRecNo,
            nNumbers = PictureCount,
            byImageIndex = (byte)ImageIndex,
            dwSnapFlagMask = (uint)SnapFlagMask,
            emAttendanceState = (EM_ATTENDANCESTATE)AttendanceState,
            nEventID = DeviceEventId,
            nErrorCode = ErrorCode,
            UTC = ParseNetTime(UtcTime),
            RealUTC = ParseNetTime(RealUtcTime),
        };

        private static string FormatNetTime(NET_TIME_EX t)
            => t.dwYear == 0
                ? string.Empty
                : new DateTime((int)t.dwYear, (int)t.dwMonth, (int)t.dwDay,
                        (int)t.dwHour, (int)t.dwMinute, (int)t.dwSecond,
                        (int)t.dwMillisecond)
                    .ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

        /// <summary>把设备墙钟转成北京时间（按 <c>Dahua:Time:TimeZone</c> 的偏移）</summary>
        private static string FormatLocalTime(NET_TIME_EX t)
        {
            if (t.dwYear == 0)
            {
                return string.Empty;
            }

            var deviceTime = new DateTime((int)t.dwYear, (int)t.dwMonth, (int)t.dwDay,
                (int)t.dwHour, (int)t.dwMinute, (int)t.dwSecond,
                (int)t.dwMillisecond, DateTimeKind.Unspecified);

            return DeviceTime.ToLocal(deviceTime).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }

        private static NET_TIME_EX ParseNetTime(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) ||
                !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                return default;
            }

            return new NET_TIME_EX
            {
                dwYear = (uint)time.Year,
                dwMonth = (uint)time.Month,
                dwDay = (uint)time.Day,
                dwHour = (uint)time.Hour,
                dwMinute = (uint)time.Minute,
                dwSecond = (uint)time.Second,
                dwMillisecond = (uint)time.Millisecond,
            };
        }
    }

    /// <summary>
    /// 抓拍事件派发器：把一条"设备原始事件（info + pic）"处理成事件管道能消费的形态
    /// —— 图片落最终目录 → 组装 <c>Events</c> → 投递队列
    ///
    /// <para>
    /// 回调用它（<c>Dahua:SnapPending:Enabled=false</c>）与后台暂存派发服务都用它，
    /// 所以两条路径产出的报文与图片路径完全一致
    /// </para>
    /// </summary>
    public sealed class SnapEventDispatcher
    {
        private readonly Settings _settings;
        private readonly AcsEventPublisher _publisher;
        private readonly ILogger<SnapEventDispatcher> _logger;

        public SnapEventDispatcher(
            Settings settings,
            AcsEventPublisher publisher,
            ILogger<SnapEventDispatcher> logger)
        {
            _settings = settings;
            _publisher = publisher;
            _logger = logger;
        }

        /// <summary>
        /// 处理一条抓拍事件：保存图片 → 组装 <c>Events</c> → 投递事件管道
        /// 返回组装出的事件（用于回填暂存记录），失败返回 null
        /// </summary>
        public Events? Dispatch(string machineSn, NET_DEV_EVENT_ACCESS_CTL_INFO info, byte[]? pic)
        {
            try
            {
                DateTime shuaTime = ResolveEventTime(info);

                // 卡号（设备上报为 16 进制）
                string cardNo = "";
                if (!string.IsNullOrWhiteSpace(info.szCardNo))
                {
                    try { cardNo = long.Parse(info.szCardNo, NumberStyles.HexNumber).ToString(); }
                    catch { cardNo = info.szCardNo; }
                }

                // 用户类型解析（UserID 可能带 "-设备SN" 后缀，只取前缀部分）
                int userType = 0, userId = 0;
                if (!string.IsNullOrEmpty(info.szUserID))
                {
                    var uid = info.szUserID;
                    int dash = uid.IndexOf('-');

                    if (dash > 0)
                    {
                        uid = uid[..dash];
                    }

                    if (uid.StartsWith("10")) { userType = 1; int.TryParse(uid[2..], out userId); }
                    else if (uid.StartsWith("20")) { userType = 2; int.TryParse(uid[2..], out userId); }
                    else if (uid.StartsWith("30")) { userType = 3; int.TryParse(uid[2..], out userId); }
                }

                string eventId = $"{machineSn}_{userType}_{userId}_{shuaTime:yyyyMMddHHmmss}";
                string picPath = "";
                string picUrl = "";

                // 保存抓拍图（暂存模式在这里才落最终目录）
                if (pic != null && pic.Length > 0 && !string.IsNullOrWhiteSpace(_settings.PicturePath))
                {
                    string dateDir = shuaTime.ToString("yyyyMMdd");
                    string baseDir = Path.Combine(_settings.PicturePath, machineSn, dateDir);
                    Directory.CreateDirectory(baseDir);

                    picPath = Path.Combine(baseDir, $"{eventId}.jpg");
                    string relativePath = Common.RemoveDriveLetter(picPath);
                    picUrl = _settings.PictureUrl + relativePath.Replace('\\', '/');

                    Common.SaveImageFromBytes(pic, picPath);
                }

                var events = new Events
                {
                    eventId = eventId,
                    data = new ExtData
                    {
                        ExtEventCardNo = info.szCardNo,
                        ExtEventPersonNo = userId.ToString(),
                        ExtEventPicture = picPath,
                        ExtEventPictureURL = picUrl,
                        Time = shuaTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        UserType = userType,
                        // 设备侧的刷卡/认证结果：true 成功、false 失败（失败事件也会入库）
                        ExtEventResult = info.bStatus,
                        // 失败原因：0x00 没有错误时不输出（保持成功事件报文与原有结构一致）
                        ExtEventErrorCode = info.nErrorCode == 0 ? null : info.nErrorCode,
                        ExtEventErrorMessage = AccessControlErrorCodes.Describe(info.nErrorCode),
                        // 大华开门方式：认证方式以设备上报为准（不再按"有没有图"猜测）
                        ExtEventOpenMethod = info.emOpenMethod == 0 ? null : (int)info.emOpenMethod,
                        ExtEventOpenMethodName = AccessControlOpenMethods.Describe((int)info.emOpenMethod)
                    },
                    srcParentIndex = machineSn,
                    srcName = machineSn,
                    srcType = "大华人脸机",
                    // 平台业务事件码按开门方式判定：人脸类 → 196893，其余 → 198914
                    eventType = AccessControlOpenMethods.IsFace((int)info.emOpenMethod) ? "196893" : "198914",
                    happenTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                };

                if (!info.bStatus)
                {
                    LogHelper.Info(
                        $"门禁事件（未通过）入库：设备 {machineSn}，用户 {userType}-{userId}，卡号 {cardNo}，方式 {AccessControlOpenMethods.Describe((int)info.emOpenMethod) ?? "未知"}，时间 {events.data.Time}，原因 {AccessControlErrorCodes.Format(info.nErrorCode)}");
                }

                // 投递到事件管道（队列 → 消费者 → 入库 + 转发下游），不阻塞调用线程；
                // 同时带上大华原始事件快照，入库时按大华字段落库
                _publisher.Publish(AcsEventEnvelope.FromEvents(
                    events,
                    AcsEventRecordFactory.SourceSdk,
                    SnapEventRawInfo.From(machineSn, info)));

                return events;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "抓拍事件派发失败：设备 {DeviceSn}", machineSn);
                LogHelper.Error("上传抓拍数据异常：", ex);
                return null;
            }
        }

        /// <summary>事件时间解析：设备上报 UTC，本地为 UTC+8</summary>
        public static DateTime ResolveEventTime(NET_DEV_EVENT_ACCESS_CTL_INFO info)
        {
            try
            {
                return ToLocalTime(info.UTC);
            }
            catch
            {
                try
                {
                    return ToLocalTime(info.RealUTC);
                }
                catch
                {
                    return DateTime.Now;
                }
            }
        }

        private static DateTime ToLocalTime(NET_TIME_EX t)
            => DeviceTime.ToLocal(new DateTime((int)t.dwYear, (int)t.dwMonth, (int)t.dwDay,
                   (int)t.dwHour, (int)t.dwMinute, (int)t.dwSecond,
                   (int)t.dwMillisecond, DateTimeKind.Unspecified));
    }
}
