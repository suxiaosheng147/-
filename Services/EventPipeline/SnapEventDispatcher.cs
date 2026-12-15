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
    /// 设备原始事件结构体快照（<c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> 的全字段投影）
    ///
    /// <para>
    /// <c>NET_DEV_EVENT_ACCESS_CTL_INFO</c> 是 SDK 的 P/Invoke 结构体（public field、含嵌套结构），
    /// Newtonsoft / System.Text.Json 默认都不序列化字段，所以这里转成属性模型。
    /// 它同时充当<b>原始报文</b>：序列化后写进事件库的 <c>Payload</c> 列，
    /// 排查/对账时可直接看到设备上报的每一个字段。
    /// </para>
    /// <para>
    /// 明确<b>不落库</b>：<c>szPwd</c>（开门密码）、<c>byReserved</c> / <c>bReserved1</c>（对齐字节），
    /// 以及与门禁业务无关的大嵌套（<c>stuObject</c> / <c>stuFileInfo</c> / <c>stuImageInfo</c> /
    /// <c>stuCustomWorkerInfo</c> / <c>stuManTemperatureInfo</c> / <c>stuCompanionInfo</c> / <c>stuTestResult</c>）。
    /// </para>
    /// </summary>
    public sealed class SnapEventRawInfo
    {
        /// <summary>设备标识（MachineSN）</summary>
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>门通道号（<c>nChannelID</c>）</summary>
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

        /// <summary>人员 ID（<c>szUserID</c>，含 <c>-设备SN</c> 后缀的设备原文）</summary>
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

        /// <summary>设备 UTC 时间（<c>yyyy-MM-dd HH:mm:ss.fff</c>）</summary>
        public string UtcTime { get; set; } = string.Empty;

        /// <summary>设备 RealUTC 时间（同格式，可为空）</summary>
        public string? RealUtcTime { get; set; }

        /// <summary>北京时间（设备 UTC + <c>Dahua:Time:TimeZone</c> 偏移，便于直接阅读）</summary>
        public string LocalTime { get; set; } = string.Empty;

        /// <summary>北京时间（RealUTC 口径，可为空）</summary>
        public string? RealLocalTime { get; set; }

        #region 结构体其余业务字段（补充成"完整原始报文"）

        /// <summary>班级（<c>szClassNumber</c>）</summary>
        public string ClassNumber { get; set; } = string.Empty;

        /// <summary>班级扩展（<c>szClassNumberEx</c>）</summary>
        public string ClassNumberEx { get; set; } = string.Empty;

        /// <summary>电话（<c>szPhoneNumber</c>）</summary>
        public string PhoneNumber { get; set; } = string.Empty;

        /// <summary>卡命名（<c>szCardName</c>）</summary>
        public string CardName { get; set; } = string.Empty;

        /// <summary>卡命名扩展（<c>szCardNameEx</c>）</summary>
        public string CardNameEx { get; set; } = string.Empty;

        /// <summary>目标识别相似度 0~100（<c>uSimilarity</c>）</summary>
        public uint Similarity { get; set; }

        /// <summary>图片信息数量（<c>nImageInfoCount</c>）</summary>
        public int ImageInfoCount { get; set; }

        /// <summary>证号（<c>szCitizenIDNo</c>）</summary>
        public string CitizenIdNo { get; set; } = string.Empty;

        /// <summary>证件姓名（<c>szCitizenName</c>）</summary>
        public string CitizenName { get; set; } = string.Empty;

        /// <summary>事件组 ID（<c>nGroupID</c>）</summary>
        public uint GroupId { get; set; }

        /// <summary>陪同者卡号个数（<c>nCompanionCardCount</c>）</summary>
        public int CompanionCardCount { get; set; }

        /// <summary>陪同者卡号（<c>szCompanionCards</c>，设备原始拼接文本）</summary>
        public string CompanionCards { get; set; } = string.Empty;

        /// <summary>是否采集卡片（<c>emCardState</c>）</summary>
        public int CardState { get; set; }

        /// <summary>结构体里的设备序列号（<c>szSN</c>）</summary>
        public string StructDeviceSn { get; set; } = string.Empty;

        /// <summary>结构体里的设备 ID（<c>szDeviceID</c>）</summary>
        public string StructDeviceId { get; set; } = string.Empty;

        /// <summary>帽子类型（<c>emHatStyle</c>）</summary>
        public int HatStyle { get; set; }

        /// <summary>帽子颜色（<c>emHatColor</c>）</summary>
        public int HatColor { get; set; }

        /// <summary>梯控触发者（<c>emLiftCallerType</c>）</summary>
        public int LiftCallerType { get; set; }

        /// <summary>口罩状态（<c>emMask</c>）</summary>
        public int MaskState { get; set; }

        /// <summary>人脸序号（<c>nFaceIndex</c>）</summary>
        public uint FaceIndex { get; set; }

        /// <summary>宿舍号（<c>szDormitoryNo</c>）</summary>
        public string DormitoryNo { get; set; } = string.Empty;

        /// <summary>学号（<c>szStudentNo</c>）</summary>
        public string StudentNo { get; set; } = string.Empty;

        /// <summary>人员类型（<c>emUserType</c>）</summary>
        public int UserType { get; set; }

        /// <summary>RealUTC 是否有效（<c>bRealUTC</c>）</summary>
        public bool RealUtcValid { get; set; }

        /// <summary>二维码（<c>szQRCode</c>）</summary>
        public string QRCode { get; set; } = string.Empty;

        /// <summary>单位名称（<c>szCompanyName</c>）</summary>
        public string CompanyName { get; set; } = string.Empty;

        /// <summary>人脸比对分值（<c>nScore</c>）</summary>
        public int Score { get; set; }

        /// <summary>人脸比对结果（<c>emFaceCheck</c>）</summary>
        public int FaceCheck { get; set; }

        /// <summary>楼栋编号（<c>nBlockId</c>）</summary>
        public uint BlockId { get; set; }

        /// <summary>区域/标段（<c>szSection</c>）</summary>
        public string Section { get; set; } = string.Empty;

        /// <summary>工种（<c>szWorkClass</c>）</summary>
        public string WorkClass { get; set; } = string.Empty;

        /// <summary>人员唯一标识（<c>szUserUniqueID</c>）</summary>
        public string UserUniqueId { get; set; } = string.Empty;

        #endregion

        /// <summary>从 SDK 结构体提取快照（即写入事件库 <c>Payload</c> 的原始报文）</summary>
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

            // 结构体其余业务字段
            ClassNumber = info.szClassNumber ?? string.Empty,
            ClassNumberEx = info.szClassNumberEx ?? string.Empty,
            PhoneNumber = info.szPhoneNumber ?? string.Empty,
            CardName = info.szCardName ?? string.Empty,
            CardNameEx = info.szCardNameEx ?? string.Empty,
            Similarity = info.uSimilarity,
            ImageInfoCount = info.nImageInfoCount,
            CitizenIdNo = info.szCitizenIDNo ?? string.Empty,
            CitizenName = info.szCitizenName ?? string.Empty,
            GroupId = info.nGroupID,
            CompanionCardCount = info.nCompanionCardCount,
            CompanionCards = info.szCompanionCards ?? string.Empty,
            CardState = (int)info.emCardState,
            StructDeviceSn = info.szSN ?? string.Empty,
            StructDeviceId = info.szDeviceID ?? string.Empty,
            HatStyle = (int)info.emHatStyle,
            HatColor = (int)info.emHatColor,
            LiftCallerType = (int)info.emLiftCallerType,
            MaskState = (int)info.emMask,
            FaceIndex = info.nFaceIndex,
            DormitoryNo = info.szDormitoryNo ?? string.Empty,
            StudentNo = info.szStudentNo ?? string.Empty,
            UserType = (int)info.emUserType,
            RealUtcValid = info.bRealUTC,
            QRCode = info.szQRCode ?? string.Empty,
            CompanyName = info.szCompanyName ?? string.Empty,
            Score = info.nScore,
            FaceCheck = (int)info.emFaceCheck,
            BlockId = info.nBlockId,
            Section = info.szSection ?? string.Empty,
            WorkClass = info.szWorkClass ?? string.Empty,
            UserUniqueId = info.szUserUniqueID ?? string.Empty,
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
    }

    /// <summary>
    /// 抓拍事件派发器：把一条"设备原始事件（info + pic）"处理成事件管道能消费的形态
    /// —— 抓拍图落最终目录 → 组装 <c>Events</c> → 带上结构体原始报文投递事件管道
    ///
    /// <para>
    /// 这是 SDK 实时回调进入事件管道的<b>唯一</b>出口（<see cref="SnapEventIngestService"/> 的后台线程调用）：
    /// 投递成功后由队列消费者完成入库与转发下游，此处不做任何暂存。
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
        /// （队列 → 消费者 → 入库 + 转发下游）
        /// </summary>
        public void Dispatch(string machineSn, NET_DEV_EVENT_ACCESS_CTL_INFO info, byte[]? pic)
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

                // 保存抓拍图到最终目录；图片失败不丢事件（按"无图事件"入库/转发，只记警告）
                if (pic != null && pic.Length > 0 && !string.IsNullOrWhiteSpace(_settings.PicturePath))
                {
                    try
                    {
                        string dateDir = shuaTime.ToString("yyyyMMdd");
                        string baseDir = Path.Combine(_settings.PicturePath, machineSn, dateDir);
                        Directory.CreateDirectory(baseDir);

                        picPath = Path.Combine(baseDir, $"{eventId}.jpg");
                        string relativePath = Common.RemoveDriveLetter(picPath);
                        picUrl = _settings.PictureUrl + relativePath.Replace('\\', '/');

                        Common.SaveImageFromBytes(pic, picPath);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(
                            ex, "抓拍图保存失败（设备 {DeviceSn}，事件 {EventId}），按无图事件投递", machineSn, eventId);
                        picPath = "";
                        picUrl = "";
                    }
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
                // 同时带上大华结构体快照：入库时既按大华字段落库，也作为原始报文写进 Payload
                _publisher.Publish(AcsEventEnvelope.FromEvents(
                    events,
                    AcsEventRecordFactory.SourceSdk,
                    SnapEventRawInfo.From(machineSn, info)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "抓拍事件派发失败：设备 {DeviceSn}", machineSn);
                LogHelper.Error("上传抓拍数据异常：", ex);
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
