using NetSDKCS;
using System.Runtime.InteropServices;
using System.Text;
using DahuaMachineDocking.WebApi.Dtos;

namespace DaHuaMachineDocking.Distribute
{
    /// <summary>
    /// 假日组 + 假日计划读写。
    ///
    /// 对应参考实现的 HolidaySetForm：
    /// 假日组   → EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP     / NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO
    /// 假日计划 → EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE / NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO
    /// 两者都通过 GetOperateConfig / SetOperateConfig 读写，lChannel 为配置下标（0-127）。
    /// 假日计划通过 nGroupNo 引用一个假日组下标，因此一次设置需要「假日组 + 引用了它的假日计划」成对下发。
    ///
    /// 设置采用「读-改-写」：先取设备现值，只覆盖请求中显式指定的部分。
    /// </summary>
    internal class SetHoliday
    {
        private const int WaitTimeMs = 5000;

        /// <summary>假日组名称字段长度（字节）</summary>
        private const int GroupNameFieldBytes = 32;

        /// <summary>假日名称字段长度（字节）</summary>
        private const int DayNameFieldBytes = 32;

        /// <summary>假日计划名称字段长度（字节）</summary>
        private const int PlanNameFieldBytes = 64;

        /// <summary>NET_ACCESSCTL_SPECIALDAY_INFO.byReserved 数组长度</summary>
        private const int SpecialDayReservedBytes = 256;

        #region 读取

        /// <summary>
        /// 读取假日组 + 假日计划。
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="groupIndex">假日组下标（0-127）</param>
        /// <param name="planIndex">假日计划下标（0-127）</param>
        /// <param name="deviceSn">设备标识（仅用于响应回填）</param>
        /// <param name="model">读取结果</param>
        /// <param name="error">失败原因</param>
        public static bool GetHoliday(IntPtr loginID, int groupIndex, int planIndex, string deviceSn,
            out HolidayConfigModel model, out string error)
        {
            model = new HolidayConfigModel { DeviceSn = deviceSn, GroupIndex = groupIndex, PlanIndex = planIndex };
            error = string.Empty;

            if (!SdkGuard.EnsureLogin(loginID, "SetHoliday.GetHoliday", out error))
                return false;

            try
            {
                object groupObj = CreateEmptyGroupInfo();
                bool groupOk = NETClient.GetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP, groupIndex,
                    ref groupObj, typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO), WaitTimeMs);

                if (!groupOk)
                {
                    error = $"读取假日组失败：{NETClient.GetLastError()}";
                    return false;
                }

                object planObj = CreateEmptyPlanInfo();
                bool planOk = NETClient.GetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE, planIndex,
                    ref planObj, typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO), WaitTimeMs);

                if (!planOk)
                {
                    error = $"读取假日计划失败：{NETClient.GetLastError()}";
                    return false;
                }

                model.Group = ToGroupModel((NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO)groupObj);
                model.Plan = ToPlanModel((NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO)planObj);
                return true;
            }
            catch (Exception ex)
            {
                error = $"读取假日配置异常：{ex.Message}";
                LogHelper.Error($"[SetHoliday] 读取假日配置异常（假日组 {groupIndex} / 假日计划 {planIndex}）：", ex);
                return false;
            }
        }

        private static HolidayGroupModel ToGroupModel(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO info)
        {
            var model = new HolidayGroupModel
            {
                Enable = info.bGroupEnable,
                Name = info.szGroupName?.Trim() ?? string.Empty
            };

            NET_ACCESSCTL_SPECIALDAY_INFO[] days = info.stuSpeciaday ?? Array.Empty<NET_ACCESSCTL_SPECIALDAY_INFO>();
            int count = Math.Clamp(info.nSpeciaday, 0, Math.Min(days.Length, ScheduleLimits.MaxHolidayDaysPerGroup));

            for (int i = 0; i < count; i++)
            {
                NET_ACCESSCTL_SPECIALDAY_INFO day = days[i];
                model.Days.Add(new HolidayDayModel
                {
                    DayName = day.szDayName?.Trim() ?? string.Empty,
                    StartTime = ToDateTimeSafe(day.stuStartTime),
                    EndTime = ToDateTimeSafe(day.stuEndTime)
                });
            }

            return model;
        }

        private static HolidayPlanModel ToPlanModel(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO info)
        {
            var model = new HolidayPlanModel
            {
                Enable = info.bSchdule,
                Name = info.szSchduleName?.Trim() ?? string.Empty,
                GroupIndex = info.nGroupNo
            };

            NET_TSECT[] sections = info.stuTimeSection ?? Array.Empty<NET_TSECT>();
            int sectionCount = Math.Clamp(info.nTimeSection, 0, Math.Min(sections.Length, ScheduleLimits.MaxSectionsPerPlan));

            // nTimeSection 为 0 时按数组长度回填，避免设备未回填个数导致全空
            if (sectionCount == 0)
                sectionCount = Math.Min(sections.Length, ScheduleLimits.MaxSectionsPerPlan);

            for (int i = 0; i < sectionCount; i++)
            {
                NET_TSECT section = sections[i];
                model.Sections.Add(new TimeSegmentModel
                {
                    Enabled = section.bEnable != 0,
                    Begin = ToTimeString(section.iBeginHour, section.iBeginMin, section.iBeginSec),
                    End = ToTimeString(section.iEndHour, section.iEndMin, section.iEndSec)
                });
            }

            int[] doors = info.nDoors ?? Array.Empty<int>();
            int doorCount = Math.Clamp(info.nDoorNum, 0, Math.Min(doors.Length, ScheduleLimits.MaxDoorsPerPlan));

            for (int i = 0; i < doorCount; i++)
                model.Doors.Add(doors[i]);

            return model;
        }

        #endregion

        #region 设置

        /// <summary>
        /// 设置假日组 + 假日计划（先写假日组，再写引用了它的假日计划）。
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="request">请求参数，未指定的字段保留设备现值</param>
        /// <param name="error">失败原因</param>
        public static bool SetHolidayConfig(IntPtr loginID, SetHolidayRequest request, out string error)
        {
            error = string.Empty;

            if (!SdkGuard.EnsureLogin(loginID, "SetHoliday.SetHolidayConfig", out error))
                return false;

            try
            {
                if (!SetGroup(loginID, request, out error))
                    return false;

                if (!SetPlan(loginID, request, out error))
                    return false;

                return true;
            }
            catch (Exception ex)
            {
                error = $"设置假日配置异常：{ex.Message}";
                LogHelper.Error($"[SetHoliday] 设置假日配置异常（假日组 {request.GroupIndex} / 假日计划 {request.PlanIndex}）：", ex);
                return false;
            }
        }

        private static bool SetGroup(IntPtr loginID, SetHolidayRequest request, out string error)
        {
            error = string.Empty;

            var info = CreateEmptyGroupInfo();
            object current = CreateEmptyGroupInfo();
            bool exists = NETClient.GetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP, request.GroupIndex,
                ref current, typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO), WaitTimeMs);

            if (exists)
                info = (NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO)current;

            info.szGroupName ??= string.Empty;
            info.stuSpeciaday ??= CreateSpecialDayArray();

            if (request.GroupEnable.HasValue)
                info.bGroupEnable = request.GroupEnable.Value;

            if (request.GroupName != null)
                info.szGroupName = TruncateToBytes(request.GroupName, GroupNameFieldBytes);

            if (request.Days != null)
            {
                if (request.Days.Count > ScheduleLimits.MaxHolidayDaysPerGroup)
                {
                    error = $"假日组最多 {ScheduleLimits.MaxHolidayDaysPerGroup} 天，收到 {request.Days.Count} 天";
                    return false;
                }

                int count = 0;

                foreach (HolidayDayModel? day in request.Days)
                {
                    if (day == null)
                        continue;

                    if (day.EndTime < day.StartTime)
                    {
                        error = $"假日「{day.DayName}」结束时间早于开始时间";
                        return false;
                    }

                    info.stuSpeciaday[count] = new NET_ACCESSCTL_SPECIALDAY_INFO
                    {
                        szDayName = TruncateToBytes(day.DayName, DayNameFieldBytes),
                        stuStartTime = NET_TIME.FromDateTime(day.StartTime),
                        stuEndTime = NET_TIME.FromDateTime(day.EndTime),
                        byReserved = new byte[SpecialDayReservedBytes]
                    };

                    count++;
                }

                // 清掉未使用的槽位，避免残留上一次配置
                for (int i = count; i < info.stuSpeciaday.Length; i++)
                    info.stuSpeciaday[i] = CreateEmptySpecialDay();

                info.nSpeciaday = count;
            }

            info.dwSize = (uint)Marshal.SizeOf(typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO));

            bool ok = NETClient.SetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP, request.GroupIndex,
                info, typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO), WaitTimeMs);

            if (!ok)
            {
                error = $"设置假日组失败：{NETClient.GetLastError()}";
                return false;
            }

            return true;
        }

        private static bool SetPlan(IntPtr loginID, SetHolidayRequest request, out string error)
        {
            error = string.Empty;

            var info = CreateEmptyPlanInfo();
            object current = CreateEmptyPlanInfo();
            bool exists = NETClient.GetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE, request.PlanIndex,
                ref current, typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO), WaitTimeMs);

            if (exists)
                info = (NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO)current;

            info.szSchduleName ??= string.Empty;
            info.stuTimeSection ??= new NET_TSECT[ScheduleLimits.MaxSectionsPerPlan];
            info.nDoors ??= new int[ScheduleLimits.MaxDoorsPerPlan];

            if (request.PlanEnable.HasValue)
                info.bSchdule = request.PlanEnable.Value;

            if (request.PlanName != null)
                info.szSchduleName = TruncateToBytes(request.PlanName, PlanNameFieldBytes);

            // 计划引用的假日组：显式指定优先；本次改动了假日组则默认引用本次的假日组下标；否则保留现值
            if (request.RefGroupIndex.HasValue)
                info.nGroupNo = request.RefGroupIndex.Value;
            else if (request.GroupEnable.HasValue || request.GroupName != null || request.Days != null)
                info.nGroupNo = request.GroupIndex;

            if (request.Sections != null)
            {
                if (request.Sections.Count > ScheduleLimits.MaxSectionsPerPlan)
                {
                    error = $"假日计划最多 {ScheduleLimits.MaxSectionsPerPlan} 个时间段，收到 {request.Sections.Count} 个";
                    return false;
                }

                int count = 0;

                for (int i = 0; i < info.stuTimeSection.Length; i++)
                {
                    NET_TSECT section = new();

                    if (i < request.Sections.Count)
                    {
                        TimeSegmentModel? segment = request.Sections[i];

                        if (segment != null && segment.Enabled)
                        {
                            if (!TryParseTime(segment.Begin, out int beginHour, out int beginMin, out int beginSec))
                            {
                                error = $"假日计划第 {i + 1} 个时间段开始时间格式非法：{segment.Begin}（应为 HH:mm:ss）";
                                return false;
                            }

                            if (!TryParseTime(segment.End, out int endHour, out int endMin, out int endSec))
                            {
                                error = $"假日计划第 {i + 1} 个时间段结束时间格式非法：{segment.End}（应为 HH:mm:ss）";
                                return false;
                            }

                            section.bEnable = 1;
                            section.iBeginHour = beginHour;
                            section.iBeginMin = beginMin;
                            section.iBeginSec = beginSec;
                            section.iEndHour = endHour;
                            section.iEndMin = endMin;
                            section.iEndSec = endSec;
                            count++;
                        }
                    }

                    info.stuTimeSection[i] = section;
                }

                info.nTimeSection = count;
            }

            if (request.Doors != null)
            {
                if (request.Doors.Count > ScheduleLimits.MaxDoorsPerPlan)
                {
                    error = $"假日计划最多 {ScheduleLimits.MaxDoorsPerPlan} 个生效门，收到 {request.Doors.Count} 个";
                    return false;
                }

                for (int i = 0; i < info.nDoors.Length; i++)
                    info.nDoors[i] = i < request.Doors.Count ? request.Doors[i] : 0;

                info.nDoorNum = request.Doors.Count;
            }

            info.dwSize = (uint)Marshal.SizeOf(typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO));

            bool ok = NETClient.SetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE, request.PlanIndex,
                info, typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO), WaitTimeMs);

            if (!ok)
            {
                error = $"设置假日计划失败：{NETClient.GetLastError()}";
                return false;
            }

            return true;
        }

        #endregion

        #region 辅助

        /// <summary>
        /// 空白假日组结构。数组与字符串字段必须全部初始化，
        /// 否则 Marshal.StructureToPtr 在写入非托管内存时会抛异常。
        /// </summary>
        private static NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO CreateEmptyGroupInfo() => new()
        {
            dwSize = (uint)Marshal.SizeOf(typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO)),
            bGroupEnable = false,
            szGroupName = string.Empty,
            nSpeciaday = 0,
            stuSpeciaday = CreateSpecialDayArray()
        };

        /// <summary>
        /// 空白假日计划结构（数组与字符串字段全部初始化）。
        /// </summary>
        private static NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO CreateEmptyPlanInfo() => new()
        {
            dwSize = (uint)Marshal.SizeOf(typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO)),
            szSchduleName = string.Empty,
            bSchdule = false,
            nGroupNo = 0,
            nTimeSection = 0,
            stuTimeSection = new NET_TSECT[ScheduleLimits.MaxSectionsPerPlan],
            nDoorNum = 0,
            nDoors = new int[ScheduleLimits.MaxDoorsPerPlan]
        };

        private static NET_ACCESSCTL_SPECIALDAY_INFO[] CreateSpecialDayArray()
        {
            var days = new NET_ACCESSCTL_SPECIALDAY_INFO[ScheduleLimits.MaxHolidayDaysPerGroup];

            for (int i = 0; i < days.Length; i++)
                days[i] = CreateEmptySpecialDay();

            return days;
        }

        private static NET_ACCESSCTL_SPECIALDAY_INFO CreateEmptySpecialDay() => new()
        {
            szDayName = string.Empty,
            stuStartTime = new NET_TIME(),
            stuEndTime = new NET_TIME(),
            byReserved = new byte[SpecialDayReservedBytes]
        };

        private static DateTime ToDateTimeSafe(NET_TIME time)
            => time.dwYear == 0 ? DateTime.MinValue : time.ToDateTime();

        private static string ToTimeString(int hour, int minute, int second)
            => $"{hour:D2}:{minute:D2}:{second:D2}";

        /// <summary>
        /// 解析 HH:mm:ss / HH:mm 形式的时间。
        /// </summary>
        private static bool TryParseTime(string? text, out int hour, out int minute, out int second)
        {
            hour = minute = second = 0;

            if (string.IsNullOrWhiteSpace(text))
                return false;

            string[] parts = text.Trim().Split(':');
            if (parts.Length < 2 || parts.Length > 3)
                return false;

            if (!int.TryParse(parts[0], out hour) || !int.TryParse(parts[1], out minute))
                return false;

            if (parts.Length == 3 && !int.TryParse(parts[2], out second))
                return false;

            return hour is >= 0 and <= 23
                && minute is >= 0 and <= 59
                && second is >= 0 and <= 59;
        }

        /// <summary>
        /// 按设备字段字节上限截断字符串（设备侧多按 ANSI 字节计长）。
        /// </summary>
        private static string TruncateToBytes(string? text, int maxBytes)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var builder = new StringBuilder();
            int used = 0;

            foreach (char c in text)
            {
                int length = Encoding.Default.GetByteCount(c.ToString());
                if (used + length > maxBytes)
                    break;

                builder.Append(c);
                used += length;
            }

            return builder.ToString();
        }

        #endregion
    }
}
