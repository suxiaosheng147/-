using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using NetSDKCS;
using System.Globalization;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 设备事件 SDK 结构体 → 业务模型投影（SDK 边界，事件管道不再接触 SDK 结构体）
    ///
    /// <para>
    /// SDK 回调线程在设备归属解析后立即调用本类完成投影，之后事件管道只传递
    /// <see cref="SnapEventRawInfo"/> 业务模型。
    /// </para>
    /// </summary>
    public static class DahuaEventMapper
    {
        /// <summary>从 SDK 结构体提取快照（即写入事件库 <c>Payload</c> 的原始报文）</summary>
        public static SnapEventRawInfo ToRawInfo(string deviceId, NET_DEV_EVENT_ACCESS_CTL_INFO info) => new()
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

        /// <summary>事件时间解析：设备上报 UTC，本地为 UTC+8（UTC→RealUTC→Now 三级回退）</summary>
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
}
