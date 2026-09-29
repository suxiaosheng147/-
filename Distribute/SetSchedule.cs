using NetSDKCS;
using System.Text;
using DahuaMachineDocking.WebApi.Dtos;

namespace DaHuaMachineDocking.Distribute
{
    /// <summary>
    /// 周计划（门禁时间计划模板）读写。
    ///
    /// 对应参考实现的 TimeScheduleForm：配置命令 "AccessTimeSchedule"，
    /// 结构体 NET_CFG_ACCESS_TIMESCHEDULE_INFO；调用 GetNewDevConfig / SetNewDevConfig 时
    /// 的 lChannel 表示计划下标（0 表示第 1 个计划模板）。
    /// stuTime 共 28 个时段，按「星期 * 4 + 第几段」排列，星期顺序为 周日、周一 … 周六。
    ///
    /// 设置采用「读-改-写」：先取设备现值，只覆盖请求中显式指定的部分，
    /// 避免把未指定的星期或字段清零。
    /// </summary>
    internal class SetSchedule
    {
        private const string CfgCmdAccessTimeSchedule = "AccessTimeSchedule";

        private const int WaitTimeMs = 10000;

        /// <summary>设备结构体里名称字段的长度（字节）</summary>
        private const int NameFieldBytes = 128;

        #region 读取

        /// <summary>
        /// 读取指定下标的周计划。
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="index">计划下标</param>
        /// <param name="deviceSn">设备标识（仅用于响应回填）</param>
        /// <param name="model">读取结果</param>
        /// <param name="error">失败原因</param>
        public static bool GetWeekSchedule(IntPtr loginID, int index, string deviceSn, out WeekScheduleModel model, out string error)
        {
            model = new WeekScheduleModel { DeviceSn = deviceSn, Index = index };
            error = string.Empty;

            if (!SdkGuard.EnsureLogin(loginID, "SetSchedule.GetWeekSchedule", out error))
                return false;

            try
            {
                object objInfo = new object();
                bool ok = NETClient.GetNewDevConfig(loginID, index, CfgCmdAccessTimeSchedule, ref objInfo,
                    typeof(NET_CFG_ACCESS_TIMESCHEDULE_INFO), WaitTimeMs);

                if (!ok)
                {
                    error = NETClient.GetLastError();
                    return false;
                }

                model = ToModel((NET_CFG_ACCESS_TIMESCHEDULE_INFO)objInfo, index, deviceSn);
                return true;
            }
            catch (Exception ex)
            {
                error = $"读取周计划异常：{ex.Message}";
                LogHelper.Error($"[SetSchedule] 读取周计划异常（下标 {index}）：", ex);
                return false;
            }
        }

        private static WeekScheduleModel ToModel(NET_CFG_ACCESS_TIMESCHEDULE_INFO info, int index, string deviceSn)
        {
            var model = new WeekScheduleModel
            {
                DeviceSn = deviceSn,
                Index = index,
                Enable = info.bEnable,
                Name = info.szName?.Trim() ?? string.Empty
            };

            NET_CFG_TIME_SECTION[] sections = info.stuTime ?? Array.Empty<NET_CFG_TIME_SECTION>();

            for (int week = 0; week < ScheduleLimits.WeekDayCount; week++)
            {
                var day = new WeekDayScheduleModel { Week = week };

                for (int i = 0; i < ScheduleLimits.MaxSectionsPerDay; i++)
                {
                    int sectionIndex = week * ScheduleLimits.MaxSectionsPerDay + i;
                    bool hasValue = sectionIndex < sections.Length;
                    NET_CFG_TIME_SECTION section = hasValue ? sections[sectionIndex] : default;

                    day.Sections.Add(new TimeSegmentModel
                    {
                        // 设备用 dwRecordMask 表示该时段是否生效
                        Enabled = hasValue && section.dwRecordMask != 0,
                        Begin = ToTimeString(section.nBeginHour, section.nBeginMin, section.nBeginSec),
                        End = ToTimeString(section.nEndHour, section.nEndMin, section.nEndSec)
                    });
                }

                model.Days.Add(day);
            }

            return model;
        }

        #endregion

        #region 设置

        /// <summary>
        /// 设置指定下标的周计划（读-改-写）。
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="request">请求参数，未指定的字段保留设备现值</param>
        /// <param name="error">失败原因</param>
        public static bool SetWeekSchedule(IntPtr loginID, SetWeekScheduleRequest request, out string error)
        {
            error = string.Empty;

            if (!SdkGuard.EnsureLogin(loginID, "SetSchedule.SetWeekSchedule", out error))
                return false;

            try
            {
                // 先取现值：计划已存在则在其基础上改，不存在（读取失败）则从空白结构开始
                NET_CFG_ACCESS_TIMESCHEDULE_INFO info = CreateEmptyInfo();
                object objInfo = new object();
                bool exists = NETClient.GetNewDevConfig(loginID, request.Index, CfgCmdAccessTimeSchedule, ref objInfo,
                    typeof(NET_CFG_ACCESS_TIMESCHEDULE_INFO), WaitTimeMs);

                if (exists)
                    info = (NET_CFG_ACCESS_TIMESCHEDULE_INFO)objInfo;

                EnsureArrays(ref info);

                if (request.Name != null)
                    info.szName = TruncateToBytes(request.Name, NameFieldBytes);

                if (request.Enable.HasValue)
                    info.bEnable = request.Enable.Value;

                if (request.Days != null)
                {
                    int slotCount = info.stuTime?.Length ?? 0;
                    if (slotCount < ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDay)
                        return Fail($"设备返回的周计划时间段数量异常（{slotCount}）", out error);

                    foreach (WeekDayScheduleModel day in request.Days)
                    {
                        if (day == null)
                            continue;

                        if (day.Week < 0 || day.Week >= ScheduleLimits.WeekDayCount)
                            return Fail($"星期 Week 取值范围 0-6（0=周日），收到 {day.Week}", out error);

                        List<TimeSegmentModel> sections = day.Sections ?? new List<TimeSegmentModel>();

                        // 只覆盖请求里给出的时段，未给出的时段保持设备现值
                        for (int i = 0; i < sections.Count && i < ScheduleLimits.MaxSectionsPerDay; i++)
                        {
                            int sectionIndex = day.Week * ScheduleLimits.MaxSectionsPerDay + i;
                            TimeSegmentModel? segment = sections[i];

                            if (segment == null || !segment.Enabled)
                            {
                                // 未启用：清空该时段
                                info.stuTime[sectionIndex].dwRecordMask = 0;
                                info.stuTime[sectionIndex].nBeginHour = 0;
                                info.stuTime[sectionIndex].nBeginMin = 0;
                                info.stuTime[sectionIndex].nBeginSec = 0;
                                info.stuTime[sectionIndex].nEndHour = 0;
                                info.stuTime[sectionIndex].nEndMin = 0;
                                info.stuTime[sectionIndex].nEndSec = 0;
                                continue;
                            }

                            if (!TryParseTime(segment.Begin, out int beginHour, out int beginMin, out int beginSec))
                                return Fail($"星期 {day.Week} 第 {i + 1} 段开始时间格式非法：{segment.Begin}（应为 HH:mm:ss）", out error);

                            if (!TryParseTime(segment.End, out int endHour, out int endMin, out int endSec))
                                return Fail($"星期 {day.Week} 第 {i + 1} 段结束时间格式非法：{segment.End}（应为 HH:mm:ss）", out error);

                            info.stuTime[sectionIndex].dwRecordMask = 1;
                            info.stuTime[sectionIndex].nBeginHour = beginHour;
                            info.stuTime[sectionIndex].nBeginMin = beginMin;
                            info.stuTime[sectionIndex].nBeginSec = beginSec;
                            info.stuTime[sectionIndex].nEndHour = endHour;
                            info.stuTime[sectionIndex].nEndMin = endMin;
                            info.stuTime[sectionIndex].nEndSec = endSec;
                        }
                    }
                }

                object write = info;
                bool ok = NETClient.SetNewDevConfig(loginID, request.Index, CfgCmdAccessTimeSchedule, write,
                    typeof(NET_CFG_ACCESS_TIMESCHEDULE_INFO), WaitTimeMs);

                if (!ok)
                {
                    error = NETClient.GetLastError();
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = $"设置周计划异常：{ex.Message}";
                LogHelper.Error($"[SetSchedule] 设置周计划异常（下标 {request.Index}）：", ex);
                return false;
            }
        }

        #endregion

        #region 辅助

        /// <summary>
        /// 空白周计划结构。字符串与数组字段必须全部初始化，且数组长度要与
        /// SDK 结构体 MarshalAs(SizeConst) 声明的长度严格一致，
        /// 否则 Marshal.StructureToPtr 写入非托管内存时会抛 ArgumentException。
        /// </summary>
        private static NET_CFG_ACCESS_TIMESCHEDULE_INFO CreateEmptyInfo() => new()
        {
            stuTime = new NET_CFG_TIME_SECTION[ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDay],
            bEnable = false,
            szName = string.Empty,
            nTimeScheduleConsumptionTimes = new int[ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDay],
            nConsumptionStrategyNums = 0,
            szConsumptionStrategy = string.Empty,
            bIsTimeExValid = false,
            stuTimeEx = new NET_CFG_TIME_SECTION[ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDayEx],
            szReserved = string.Empty
        };

        /// <summary>
        /// 补齐设备返回结构中可能为空数组 / 空字符串的字段，保证可以原样写回。
        /// 注意数组长度必须与结构体声明的 SizeConst 一致（stuTime 为 28，stuTimeEx 为 42）。
        /// </summary>
        private static void EnsureArrays(ref NET_CFG_ACCESS_TIMESCHEDULE_INFO info)
        {
            info.stuTime = EnsureLength(info.stuTime, ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDay);
            info.stuTimeEx = EnsureLength(info.stuTimeEx, ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDayEx);
            info.nTimeScheduleConsumptionTimes = EnsureLength(info.nTimeScheduleConsumptionTimes,
                ScheduleLimits.WeekDayCount * ScheduleLimits.MaxSectionsPerDay);
            info.szName ??= string.Empty;
            info.szConsumptionStrategy ??= string.Empty;
            info.szReserved ??= string.Empty;
        }

        /// <summary>
        /// 按结构体声明的长度校正数组；已有内容按序保留（超出部分丢弃，不足部分补默认值）。
        /// </summary>
        private static T[] EnsureLength<T>(T[]? source, int length)
        {
            if (source != null && source.Length == length)
                return source;

            var result = new T[length];

            if (source != null)
            {
                int copy = Math.Min(source.Length, length);
                Array.Copy(source, result, copy);
            }

            return result;
        }

        private static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }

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
