using NetSDKCS;
using System.Runtime.InteropServices;
using System.Text;

namespace DaHuaMachineDocking.Distribute
{
    internal class SetDoor
    {
        private readonly static string CFG_CMD_ACCESSTIMESCHEDULE = "AccessTimeSchedule";

        /// <summary>门禁事件配置（对应 NET_CFG_ACCESS_EVENT_INFO，含 emState 运行状态）。</summary>
        private readonly static string CFG_CMD_ACCESS_EVENT = "AccessControl";

        /// <summary>
        /// 周计划模板名称字段长度（NET_CFG_ACCESS_TIMESCHEDULE_INFO.szName，字节）
        /// </summary>
        private const int TIME_SCHEDULE_NAME_BYTES = 128;


        /// <summary>
        /// 假日组/假日计划下标取值范围（通道号 0-127）
        /// </summary>
        private const int HOLIDAY_INDEX_MAX = 127;

        /// <summary>
        /// 每个假日组内最大的假日数
        /// </summary>
        private const int HOLIDAY_DAY_MAX = 16;

        /// <summary>
        /// 假日计划时间段个数（NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO.stuTimeSection）
        /// </summary>
        private const int HOLIDAY_SECTION_MAX = 6;

        /// <summary>
        /// 假日计划最多应用的门口数（NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO.nDoors）
        /// </summary>
        private const int HOLIDAY_DOOR_MAX = 64;


        private static Time time = new ();

        private static NET_CFG_ACCESS_TIMESCHEDULE_INFO timeSchedule = new ();

        /// <summary>
        /// 最近一次周计划下发内容（含星期语义），供回填「周计划时间点结果」使用
        /// </summary>
        private static string _lastTimeScheduleRequest = string.Empty;

        /// <summary>
        /// 最近一次周计划请求里 TimePeriods 对应的 Week 值（用于判断下发时是按星期还是按模板时间段）
        /// </summary>
        private static readonly List<int> _lastTimePeriodWeeks = [];

        public SetDoor()
        {
            timeSchedule = new();
        }

        public static bool GetConfig(IntPtr loginID)
        {

            SdkGuard.ThrowIfInvalid(loginID, "SetDoor");
            bool bRet = false;
            try
            {
                object objInfo = new object();
                bRet = NETClient.GetNewDevConfig(loginID, 0, CFG_CMD_ACCESSTIMESCHEDULE, ref objInfo, typeof(NET_CFG_ACCESS_TIMESCHEDULE_INFO), 10000);
                if (!bRet)
                {
                    
                    LogHelper.Error("获取失败！"+ NETClient.GetLastError());
                }
                else
                {
                    timeSchedule = (NET_CFG_ACCESS_TIMESCHEDULE_INFO)objInfo;
                }

                return bRet;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"SetDoor 读取时间模板失败：{ex.Message}", ex);
                return true;
            }
            
        }

        /// <summary>
        /// 设置门禁时间
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="data"></param>
        /// <returns></returns>
        /// <summary>
        /// 设置门禁运行状态（正常 / 常开 / 常闭）。
        /// 先读当前配置（<c>NET_CFG_ACCESS_EVENT_INFO</c>），只改 <c>emState</c> 再写回，
        /// 避免覆盖同结构体里的其他门禁参数。
        /// </summary>
        public static (bool Ok, string? Error) SetAccessState(IntPtr loginID, int channel, EM_CFG_ACCESS_STATE state)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetDoor.SetAccessState");

            try
            {
                object raw = new object();

                if (!NETClient.GetNewDevConfig(
                        loginID, channel, CFG_CMD_ACCESS_EVENT, ref raw, typeof(NET_CFG_ACCESS_EVENT_INFO), 10000))
                {
                    return (false, NETClient.GetLastError());
                }

                var config = (NET_CFG_ACCESS_EVENT_INFO)raw;

                if (config.emState == state)
                {
                    return (true, null);
                }

                config.emState = state;

                return NETClient.SetNewDevConfig(
                    loginID, channel, CFG_CMD_ACCESS_EVENT, (object)config, typeof(NET_CFG_ACCESS_EVENT_INFO), 10000)
                    ? (true, null)
                    : (false, NETClient.GetLastError());
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static bool SetTime(IntPtr loginID, DoorData data)
        {
            return SetTime(loginID, data, out _);
        }

        /// <summary>
        /// 设置门禁时间（周计划模板 + 周计划时间段），并通过 <paramref name="detail"/> 返回本次下发的请求内容与设备返回信息
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="data">门禁数据</param>
        /// <param name="detail">下发结果明细（请求内容 / 设备返回 / 错误信息）</param>
        /// <returns>下发是否成功</returns>
        public static bool SetTime(IntPtr loginID, DoorData data, out DoorIssueDetail detail)
        {
            detail = new DoorIssueDetail();
            SdkGuard.ThrowIfInvalid(loginID, "SetDoor");
            int groupID = data.groupID;
            timeSchedule.bEnable = true;
            _lastTimePeriodWeeks.Clear();
            _lastTimeScheduleRequest = string.Empty;

            string name= data.name;
            if (string.IsNullOrWhiteSpace(name))
            {
                name= groupID.ToString();
            }


            timeSchedule.szName = ToFixedString(name, TIME_SCHEDULE_NAME_BYTES);
            timeSchedule.stuTime = new NET_CFG_TIME_SECTION[28];

            //判断
            if (data.TimePeriods!=null && data.TimePeriods.Count > 0)
            {

                foreach (var item in data.TimePeriods)
                {
                    SetTime(item);
                    _lastTimePeriodWeeks.Add(item.Week);
                }
            }
            else
            {
                for (int i = 0; i < 7; i++)
                {
                    SetTime(data,i);
                }
            }

            // 下发内容在写入配置后生成，保证回填报文与本次实际下发一致
            _lastTimeScheduleRequest = BuildTimeScheduleRequest(groupID);


            bool ret = SetConfig(loginID, groupID, out string error);

            detail.Success = ret;
            detail.RequestContent = _lastTimeScheduleRequest;
            detail.PlainContent = BuildTimePeriodRequest(groupID);
            detail.ResponseContent = ret
                ? $"下发成功（{CFG_CMD_ACCESSTIMESCHEDULE}）"
                : error;
            detail.ErrorMessage = ret ? null : error;

            return ret;

        }

        /// <summary>
        /// 构造周计划下发内容（模板信息 + 星期 + 每天的时间段），用于下发结果回填。
        /// stuTime 共 28 个时间点：下标 / 4 为星期（0=星期天，1=星期一 … 6=星期六），下标 % 4 为当天的第几个时间段。
        /// </summary>
        /// <param name="groupID">周计划通道号（模板编号）</param>
        private static string BuildTimeScheduleRequest(int groupID)
        {
            try
            {
                NET_CFG_TIME_SECTION[] sections = timeSchedule.stuTime ?? Array.Empty<NET_CFG_TIME_SECTION>();
                var dayList = new List<object>(7);

                for (int week = 0; week < 7; week++)
                {
                    var sectionList = new List<object>(4);

                    for (int slot = 0; slot < 4; slot++)
                    {
                        int index = week * 4 + slot;

                        if (index >= sections.Length)
                        {
                            break;
                        }

                        sectionList.Add(new
                        {
                            index = slot + 1,
                            enable = sections[index].dwRecordMask == 1,
                            begin = $"{sections[index].nBeginHour:D2}:{sections[index].nBeginMin:D2}",
                            end = $"{sections[index].nEndHour:D2}:{sections[index].nEndMin:D2}"
                        });
                    }

                    dayList.Add(new
                    {
                        week = ToWeekCode(week),
                        weekName = ToWeekName(week),
                        timeSections = sectionList
                    });
                }

                return JsonHepler.ToJson(new
                {
                    cfgCmd = CFG_CMD_ACCESSTIMESCHEDULE,
                    groupID,
                    enable = timeSchedule.bEnable,
                    name = timeSchedule.szName,
                    days = dayList
                });
            }
            catch (Exception ex)
            {
                // 仅用于结果回填，序列化失败不影响下发
                LogHelper.Error("构造周计划下发内容失败！" + ex.Message);
                return string.Empty;
            }
        }

        /// <summary>
        /// 构造周计划时间点下发内容（只列时间段，按「星期几 + 时段号」组织），用于回填 IssueTimePeriodResult
        /// </summary>
        /// <param name="groupID">周计划通道号（模板编号）</param>
        private static string BuildTimePeriodRequest(int groupID)
        {
            try
            {
                NET_CFG_TIME_SECTION[] sections = timeSchedule.stuTime ?? Array.Empty<NET_CFG_TIME_SECTION>();
                var timePeriodList = new List<object>(sections.Length);

                for (int week = 0; week < 7; week++)
                {
                    for (int slot = 0; slot < 4; slot++)
                    {
                        int index = week * 4 + slot;

                        if (index >= sections.Length)
                        {
                            break;
                        }

                        timePeriodList.Add(new
                        {
                            week = ToWeekCode(week),
                            weekName = ToWeekName(week),
                            index = slot + 1,
                            enable = sections[index].dwRecordMask == 1,
                            begin = $"{sections[index].nBeginHour:D2}:{sections[index].nBeginMin:D2}",
                            end = $"{sections[index].nEndHour:D2}:{sections[index].nEndMin:D2}"
                        });
                    }
                }

                return JsonHepler.ToJson(new
                {
                    cfgCmd = CFG_CMD_ACCESSTIMESCHEDULE,
                    groupID,
                    timePeriods = timePeriodList
                });
            }
            catch (Exception ex)
            {
                LogHelper.Error("构造周计划时间点下发内容失败！" + ex.Message);
                return string.Empty;
            }
        }

        /// <summary>
        /// 把设备 stuTime 下标 / 4 得到的星期序号转换为平台口径的 Week 值（与 TimePeriod.Week 一致）
        /// </summary>
        private static int ToWeekCode(int week)
        {
            return week switch
            {
                0 => 6, // 星期天
                1 => 0, // 星期一
                2 => 1, // 星期二
                3 => 2, // 星期三
                4 => 3, // 星期四
                5 => 4, // 星期五
                6 => 5, // 星期六
                _ => week
            };
        }

        /// <summary>
        /// 星期序号（0=星期天，1=星期一 … 6=星期六）转中文名称
        /// </summary>
        private static string ToWeekName(int week)
        {
            return week switch
            {
                0 => "星期天",
                1 => "星期一",
                2 => "星期二",
                3 => "星期三",
                4 => "星期四",
                5 => "星期五",
                6 => "星期六",
                _ => string.Empty
            };
        }
        /// <summary>
        /// 设置门禁时间
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="item"></param>
        /// <param name="week">0=星期天 ，1=星期一 2=星期二，3=星期三 4=星期四，5=星期五 6=星期六</param>
        /// <returns></returns>
        private static bool SetTime(DoorData item, int week)
        {
            timeSchedule.stuTime[week * 4].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4].nBeginHour = ReadTime(item.fromTime1, item.toTime1).startHour;
            timeSchedule.stuTime[week * 4].nBeginMin = ReadTime(item.fromTime1, item.toTime1).startMin;
            timeSchedule.stuTime[week * 4].nEndHour = ReadTime(item.fromTime1, item.toTime1).endHour;
            timeSchedule.stuTime[week * 4].nEndMin = ReadTime(item.fromTime1, item.toTime1).endMin;

            timeSchedule.stuTime[week * 4 + 1].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4 + 1].nBeginHour = ReadTime(item.fromTime2, item.toTime2).startHour;
            timeSchedule.stuTime[week * 4 + 1].nBeginMin = ReadTime(item.fromTime2, item.toTime2).startMin;
            timeSchedule.stuTime[week * 4 + 1].nEndHour = ReadTime(item.fromTime2, item.toTime2).endHour;
            timeSchedule.stuTime[week * 4 + 1].nEndMin = ReadTime(item.fromTime2, item.toTime2).endMin;

            timeSchedule.stuTime[week * 4 + 2].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4 + 2].nBeginHour = ReadTime(item.fromTime3, item.toTime3).startHour;
            timeSchedule.stuTime[week * 4 + 2].nBeginMin = ReadTime(item.fromTime3, item.toTime3).startMin;
            timeSchedule.stuTime[week * 4 + 2].nEndHour = ReadTime(item.fromTime3, item.toTime3).endHour;
            timeSchedule.stuTime[week * 4 + 2].nEndMin = ReadTime(item.fromTime3, item.toTime3).endMin;

            timeSchedule.stuTime[week * 4 + 3].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4 + 3].nBeginHour = ReadTime(item.fromTime4, item.toTime4).startHour;
            timeSchedule.stuTime[week * 4 + 3].nBeginMin = ReadTime(item.fromTime4, item.toTime4).startMin;
            timeSchedule.stuTime[week * 4 + 3].nEndHour = ReadTime(item.fromTime4, item.toTime4).endHour;
            timeSchedule.stuTime[week * 4 + 3].nEndMin = ReadTime(item.fromTime4, item.toTime4).endMin;
            return true;
        }
        /// <summary>
        /// 设置门禁时间
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="item"></param>
        /// <param name="week">0=星期天 ，1=星期一 2=星期二，3=星期三 4=星期四，5=星期五 6=星期六</param>
        /// <returns></returns>
        private static bool SetTime( TimePeriod item)
        {
            //0=星期天 ，1=星期一 2=星期二，3=星期三 4=星期四，5=星期五 6=星期六
            int week = item.Week;

            //ToTimePeriod(0, weekTime.MondayTimeGroup),//1=星期一
            //ToTimePeriod(1, weekTime.TuesdayTimeGroup),//2=星期二
            //ToTimePeriod(2, weekTime.WednesdayTimeGroup),//3=星期三
            //ToTimePeriod(3, weekTime.ThursdayTimeGroup),// 4=星期四
            //ToTimePeriod(4, weekTime.FridayTimeGroup),// 5=星期五
            //ToTimePeriod(5, weekTime.SaturdayTimeGroup),// 6=星期六
            //ToTimePeriod(6, weekTime.SundayTimeGroup),// 0=星期天
            //int week = (item.Week + 1) % 7;
            switch (item.Week)
            {
                case 0:
                    week = 1;
                    break;
                case 1:
                    week = 2;
                    break;
                case 2:
                    week = 3;
                    break;
                case 3:
                    week = 4;
                    break;
                case 4:
                    week = 5;
                    break;
                case 5:
                    week = 6;
                    break;
                case 6:
                    week = 0;
                    break;
                default:
                    break;
            }

            timeSchedule.stuTime[week * 4].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4].nBeginHour = ReadTime(item.FromTime1, item.ToTime1).startHour;




            timeSchedule.stuTime[week * 4].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4].nBeginHour = ReadTime(item.FromTime1, item.ToTime1).startHour;
            timeSchedule.stuTime[week * 4].nBeginMin = ReadTime(item.FromTime1, item.ToTime1).startMin;
            timeSchedule.stuTime[week * 4].nEndHour = ReadTime(item.FromTime1, item.ToTime1).endHour;
            timeSchedule.stuTime[week * 4].nEndMin = ReadTime(item.FromTime1, item.ToTime1).endMin;

            timeSchedule.stuTime[week * 4 + 1].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4 + 1].nBeginHour = ReadTime(item.FromTime2, item.ToTime2).startHour;
            timeSchedule.stuTime[week * 4 + 1].nBeginMin = ReadTime(item.FromTime2, item.ToTime2).startMin;
            timeSchedule.stuTime[week * 4 + 1].nEndHour = ReadTime(item.FromTime2, item.ToTime2).endHour;
            timeSchedule.stuTime[week * 4 + 1].nEndMin = ReadTime(item.FromTime2, item.ToTime2).endMin;

            timeSchedule.stuTime[week * 4 + 2].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4 + 2].nBeginHour = ReadTime(item.FromTime3, item.ToTime3).startHour;
            timeSchedule.stuTime[week * 4 + 2].nBeginMin = ReadTime(item.FromTime3, item.ToTime3).startMin;
            timeSchedule.stuTime[week * 4 + 2].nEndHour = ReadTime(item.FromTime3, item.ToTime3).endHour;
            timeSchedule.stuTime[week * 4 + 2].nEndMin = ReadTime(item.FromTime3, item.ToTime3).endMin;

            timeSchedule.stuTime[week * 4 + 3].dwRecordMask = 1;
            timeSchedule.stuTime[week * 4 + 3].nBeginHour = ReadTime(item.FromTime4, item.ToTime4).startHour;
            timeSchedule.stuTime[week * 4 + 3].nBeginMin = ReadTime(item.FromTime4, item.ToTime4).startMin;
            timeSchedule.stuTime[week * 4 + 3].nEndHour = ReadTime(item.FromTime4, item.ToTime4).endHour;
            timeSchedule.stuTime[week * 4 + 3].nEndMin = ReadTime(item.FromTime4, item.ToTime4).endMin;
            return true;
        }
        public static Time ReadTime(string fromTime, string toTime)
        {
            if (!string.IsNullOrEmpty(fromTime) && !string.IsNullOrEmpty(toTime))
            {
                var fromTime1 = fromTime.Split(':').Select(w => int.Parse(w)).ToArray();
                var toTime1 = toTime.Split(':').Select(w => int.Parse(w)).ToArray();
                time.startHour = fromTime1[0];
                time.startMin = fromTime1[1];
                time.endHour = toTime1[0];
                time.endMin = toTime1[1];
            }
            else
            {
                time.startHour = 0;
                time.startMin = 0;
                time.endHour = 0;
                time.endMin = 0;
            }
            return time;
        }

        private static bool SetConfig(IntPtr loginID,int groupID, out string error)
        {
            error = string.Empty;
            bool bRet = false;
            try
            {
                object objInfo = timeSchedule;
                bRet = NETClient.SetNewDevConfig(loginID, groupID, CFG_CMD_ACCESSTIMESCHEDULE, objInfo, typeof(NET_CFG_ACCESS_TIMESCHEDULE_INFO), 10000);
                if (!bRet)
                {
                    error = NETClient.GetLastError();
                    LogHelper.Error("设置失败！SetConfig");
                }
            }
            catch (NETClientExcetion nex)
            {
                error = nex.Message;
                LogHelper.Error(nex.Message);
            }
            catch (Exception ex)
            {
                error = ex.Message;
               LogHelper.Error("设置失败！SetConfig"+ ex.Message);
            }
            return bRet;
        }



        #region 假日计划下发

        /// <summary>
        /// 下发假日计划（假日组 + 假日计划时间段），对齐 AccessDemo2s 中 HolidaySetForm 的做法：
        /// 假日组使用 EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP（通道为假日组序号），
        /// 假日计划使用 EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE（通道为假日计划序号）。
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="groups">假日组数据集合（HolidayGroupData.HolidayPeriodData 为对应的假日计划）</param>
        /// <param name="doorNo">假日计划生效的门通道号</param>
        /// <returns>全部下发成功返回 true；无数据时返回 true</returns>
        public static bool SetHoliday(IntPtr loginID, List<HolidayGroupData> groups, int doorNo)
        {
            return SetHoliday(loginID, groups, doorNo, out _);
        }

        /// <summary>
        /// 下发假日计划（假日组 + 假日计划时间段），并通过 <paramref name="details"/> 按「假日组 / 假日计划」逐条返回下发结果
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="groups">假日组数据集合（HolidayGroupData.HolidayPeriodData 为对应的假日计划）</param>
        /// <param name="doorNo">假日计划生效的门通道号</param>
        /// <param name="details">下发结果明细（每个假日组一条，组内每个假日计划一条）</param>
        /// <returns>全部下发成功返回 true；无数据时返回 true</returns>
        public static bool SetHoliday(IntPtr loginID, List<HolidayGroupData> groups, int doorNo, out List<HolidayIssueDetail> details)
        {
            details = [];

            if (groups == null || groups.Count == 0)
            {
                return true;
            }

            bool allSuccess = true;

            foreach (var group in groups)
            {
                if (group == null)
                {
                    continue;
                }

                var groupDetail = new HolidayIssueDetail
                {
                    HolidayGroupNo = group.HolidayGroupNo ?? string.Empty
                };
                details.Add(groupDetail);

                // 1. 下发假日组（假日日期列表）
                if (!SetHolidayGroup(loginID, group, groupDetail))
                {
                    allSuccess = false;
                }

                // 2. 下发该假日组下的每个假日计划（时间段 + 生效门）
                if (group.HolidayPeriodData == null)
                {
                    continue;
                }

                foreach (var period in group.HolidayPeriodData)
                {
                    if (period == null)
                    {
                        continue;
                    }

                    var planDetail = new HolidayPlanIssueDetail();
                    groupDetail.Plans.Add(planDetail);

                    if (!SetHolidaySchedule(loginID, group, period, doorNo, planDetail))
                    {
                        allSuccess = false;
                    }
                }
            }

            return allSuccess;
        }

        /// <summary>
        /// 设置假日组（假日日期列表），对应 NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="group">假日组数据，HolidayGroupNo 为组序号（通道号）</param>
        /// <param name="detail">本次下发的明细（请求内容 / 设备返回 / 错误信息）</param>
        private static bool SetHolidayGroup(IntPtr loginID, HolidayGroupData group, HolidayIssueDetail detail)
        {
            if (group == null || !int.TryParse(group.HolidayGroupNo, out int groupIndex)
                || groupIndex < 0 || groupIndex > HOLIDAY_INDEX_MAX)
            {
                detail.Success = false;
                detail.ErrorMessage = $"非法的假日组序号：{group?.HolidayGroupNo}";
                LogHelper.Error($"设置假日组失败！{detail.ErrorMessage}");
                return false;
            }

            var groupInfo = new NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO
            {
                dwSize = (uint)Marshal.SizeOf(typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO)),
                bGroupEnable = true,
                szGroupName = ToFixedString(group.GroupName, 32),
                nSpeciaday = 0,
                stuSpeciaday = new NET_ACCESSCTL_SPECIALDAY_INFO[HOLIDAY_DAY_MAX]
            };

            if (group.HolidayPeriodData != null)
            {
                foreach (var period in group.HolidayPeriodData)
                {
                    if (period == null || groupInfo.nSpeciaday >= HOLIDAY_DAY_MAX)
                    {
                        break;
                    }

                    groupInfo.stuSpeciaday[groupInfo.nSpeciaday] = new NET_ACCESSCTL_SPECIALDAY_INFO
                    {
                        szDayName = ToFixedString(period.HolidayPlanNo, 32),
                        stuStartTime = ToNetTime(period.StartDate),
                        stuEndTime = ToNetTime(period.EndDate),
                        byReserved = new byte[256]
                    };
                    groupInfo.nSpeciaday++;
                }
            }

            object obj = groupInfo;
            bool ret = NETClient.SetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP, groupIndex,
                obj, typeof(NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO), 5000);

            detail.Success = ret;
            detail.RequestContent = BuildHolidayGroupRequest(groupIndex, groupInfo);
            detail.ResponseContent = ret
                ? $"下发成功（{EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP}，通道 {groupIndex}）"
                : NETClient.GetLastError();
            detail.ErrorMessage = ret ? null : detail.ResponseContent;

            if (!ret)
            {
                LogHelper.Error($"设置假日组失败！序号：{groupIndex}，{NETClient.GetLastError()}");
            }
            return ret;
        }

        /// <summary>
        /// 构造假日组下发内容（假日名称 + 生效日期），用于下发结果回填
        /// </summary>
        private static string BuildHolidayGroupRequest(int groupIndex, NET_CFG_ACCESSCTL_SPECIALDAY_GROUP_INFO groupInfo)
        {
            try
            {
                int dayCount = Math.Clamp(groupInfo.nSpeciaday, 0, HOLIDAY_DAY_MAX);
                NET_ACCESSCTL_SPECIALDAY_INFO[] days = groupInfo.stuSpeciaday ?? Array.Empty<NET_ACCESSCTL_SPECIALDAY_INFO>();
                var dayList = new List<object>(dayCount);

                for (int i = 0; i < dayCount && i < days.Length; i++)
                {
                    dayList.Add(new
                    {
                        name = days[i].szDayName,
                        startTime = ToNetTimeString(days[i].stuStartTime),
                        endTime = ToNetTimeString(days[i].stuEndTime)
                    });
                }

                return JsonHepler.ToJson(new
                {
                    operateType = EM_CFG_OPERATE_TYPE.SPECIALDAY_GROUP.ToString(),
                    channel = groupIndex,
                    enable = groupInfo.bGroupEnable,
                    groupName = groupInfo.szGroupName,
                    dayCount,
                    days = dayList
                });
            }
            catch (Exception ex)
            {
                LogHelper.Error("构造假日组下发内容失败！" + ex.Message);
                return string.Empty;
            }
        }

        /// <summary>
        /// 设置假日计划（时间段 + 生效门），对应 NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="group">假日计划所属的假日组</param>
        /// <param name="period">假日计划数据，HolidayPlanNo 为计划序号（通道号）</param>
        /// <param name="doorNo">生效的门通道号</param>
        /// <param name="detail">本次下发的明细（请求内容 / 设备返回 / 错误信息）</param>
        private static bool SetHolidaySchedule(IntPtr loginID, HolidayGroupData group, HolidayPeriodData period, int doorNo, HolidayPlanIssueDetail detail)
        {
            if (period == null || !int.TryParse(period.HolidayPlanNo, out int planIndex)
                || planIndex < 0 || planIndex > HOLIDAY_INDEX_MAX)
            {
                detail.Success = false;
                detail.ErrorMessage = $"非法的假日计划序号：{period?.HolidayPlanNo}";
                LogHelper.Error($"设置假日计划失败！{detail.ErrorMessage}");
                return false;
            }

            int groupIndex = 0;
            if (group != null && !int.TryParse(group.HolidayGroupNo, out groupIndex))
            {
                groupIndex = 0;
            }

            var schedule = new NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO
            {
                dwSize = (uint)Marshal.SizeOf(typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO)),
                szSchduleName = ToFixedString(group?.GroupName, 64),
                bSchdule = true,
                nGroupNo = groupIndex,
                nTimeSection = 4,
                stuTimeSection = new NET_TSECT[HOLIDAY_SECTION_MAX],
                nDoorNum = 1,
                nDoors = new int[HOLIDAY_DOOR_MAX],
            };

            // 生效门通道号：按现有数据字段推导（AuthRuleDoorData.Code / DoorData.groupID）
            schedule.nDoors[0] = 0;

            SetHolidayTimeSection(schedule.stuTimeSection, 0, period.FromTime1, period.ToTime1);
            SetHolidayTimeSection(schedule.stuTimeSection, 1, period.FromTime2, period.ToTime2);
            SetHolidayTimeSection(schedule.stuTimeSection, 2, period.FromTime3, period.ToTime3);
            SetHolidayTimeSection(schedule.stuTimeSection, 3, period.FromTime4, period.ToTime4);

            object obj = schedule;
            bool ret = NETClient.SetOperateConfig(loginID, EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE, planIndex,
                obj, typeof(NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO), 5000);

            detail.HolidayPlanNo = period.HolidayPlanNo ?? string.Empty;
            detail.HolidayGroupNo = group?.HolidayGroupNo ?? string.Empty;
            detail.Success = ret;
            detail.RequestContent = BuildHolidayScheduleRequest(planIndex, schedule);
            detail.ResponseContent = ret
                ? $"下发成功（{EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE}，通道 {planIndex}）"
                : NETClient.GetLastError();
            detail.ErrorMessage = ret ? null : detail.ResponseContent;

            if (!ret)
            {
                LogHelper.Error($"设置假日计划失败！序号：{planIndex}，{NETClient.GetLastError()}");
            }
            return ret;
        }

        /// <summary>
        /// 构造假日计划下发内容（时间段 + 生效门），用于下发结果回填
        /// </summary>
        private static string BuildHolidayScheduleRequest(int planIndex, NET_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE_INFO schedule)
        {
            try
            {
                NET_TSECT[] sections = schedule.stuTimeSection ?? Array.Empty<NET_TSECT>();
                int sectionCount = Math.Min(sections.Length, HOLIDAY_SECTION_MAX);
                var sectionList = new List<object>(sectionCount);

                for (int i = 0; i < sectionCount; i++)
                {
                    sectionList.Add(new
                    {
                        index = i,
                        enable = sections[i].bEnable != 0,
                        begin = $"{sections[i].iBeginHour:D2}:{sections[i].iBeginMin:D2}:{sections[i].iBeginSec:D2}",
                        end = $"{sections[i].iEndHour:D2}:{sections[i].iEndMin:D2}:{sections[i].iEndSec:D2}"
                    });
                }

                int[] doors = schedule.nDoors ?? Array.Empty<int>();
                int doorCount = Math.Clamp(schedule.nDoorNum, 0, Math.Min(doors.Length, HOLIDAY_DOOR_MAX));
                var doorList = new List<int>(doorCount);

                for (int i = 0; i < doorCount; i++)
                {
                    doorList.Add(doors[i]);
                }

                return JsonHepler.ToJson(new
                {
                    operateType = EM_CFG_OPERATE_TYPE.SPECIALDAYS_SCHEDULE.ToString(),
                    channel = planIndex,
                    groupNo = schedule.nGroupNo,
                    enable = schedule.bSchdule,
                    name = schedule.szSchduleName,
                    timeSections = sectionList,
                    doors = doorList
                });
            }
            catch (Exception ex)
            {
                LogHelper.Error("构造假日计划下发内容失败！" + ex.Message);
                return string.Empty;
            }
        }

        /// <summary>
        /// NET_TIME 转 "yyyy-MM-dd HH:mm:ss" 文本
        /// </summary>
        private static string ToNetTimeString(NET_TIME time)
        {
            return $"{time.dwYear:D4}-{time.dwMonth:D2}-{time.dwDay:D2} {time.dwHour:D2}:{time.dwMinute:D2}:{time.dwSecond:D2}";
        }

        /// <summary>
        /// 填充假日计划的一个时间段（时:分:秒）
        /// </summary>
        private static void SetHolidayTimeSection(NET_TSECT[] sections, int index, string fromTime, string toTime)
        {
            if (sections == null || index < 0 || index >= sections.Length)
            {
                return;
            }

            var section = new NET_TSECT { bEnable = 0 };

            if (TryParseTime(fromTime, out int beginHour, out int beginMin, out int beginSec)
                && TryParseTime(toTime, out int endHour, out int endMin, out int endSec))
            {
                section.bEnable = 1;
                section.iBeginHour = beginHour;
                section.iBeginMin = beginMin;
                section.iBeginSec = beginSec;
                section.iEndHour = endHour;
                section.iEndMin = endMin;
                section.iEndSec = endSec;
            }

            sections[index] = section;
        }

        /// <summary>
        /// 解析“时:分”或“时:分:秒”格式时间
        /// </summary>
        private static bool TryParseTime(string value, out int hour, out int min, out int sec)
        {
            hour = 0;
            min = 0;
            sec = 0;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var parts = value.Split(':');
            if (parts.Length < 2
                || !int.TryParse(parts[0], out hour)
                || !int.TryParse(parts[1], out min))
            {
                return false;
            }

            if (parts.Length > 2)
            {
                int.TryParse(parts[2], out sec);
            }
            return true;
        }

        /// <summary>
        /// 把“2017-01-01T 00:00:00”之类的日期字符串转换为 NET_TIME
        /// </summary>
        private static NET_TIME ToNetTime(string date)
        {
            var netTime = new NET_TIME();
            if (string.IsNullOrWhiteSpace(date))
            {
                return netTime;
            }

            if (DateTime.TryParse(date.Replace("T", " ").Trim(),
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out DateTime dt))
            {
                netTime.dwYear = (uint)dt.Year;
                netTime.dwMonth = (uint)dt.Month;
                netTime.dwDay = (uint)dt.Day;
                netTime.dwHour = (uint)dt.Hour;
                netTime.dwMinute = (uint)dt.Minute;
                netTime.dwSecond = (uint)dt.Second;
            }
            return netTime;
        }

        /// <summary>
        /// 把字符串写成 SDK 定长字符串字段的值（与 ByValTStr 一致：超长按字节截断，剩余字节为 \0）。
        /// 返回值按第一个 \0 截断，避免回填报文里出现大量 \u0000 填充。
        /// </summary>
        private static string ToFixedString(string value, int maxBytes)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            byte[] nameArray = Encoding.Default.GetBytes(value);
            int count = nameArray.Length < maxBytes ? nameArray.Length : maxBytes;
            byte[] tempArray = new byte[maxBytes];
            for (int i = 0; i < count; i++)
            {
                tempArray[i] = nameArray[i];
            }

            int end = Array.IndexOf(tempArray, (byte)0);
            return Encoding.Default.GetString(tempArray, 0, end < 0 ? tempArray.Length : end);
        }

        #endregion
    }

    /// <summary>
    /// 周计划（模板 + 时间段）下发明细，用于回填 OperationDoorResult
    /// </summary>
    internal class DoorIssueDetail
    {
        /// <summary>下发是否成功</summary>
        public bool Success { get; set; }

        /// <summary>下发给设备的请求内容（JSON 文本）</summary>
        public string RequestContent { get; set; } = string.Empty;

        /// <summary>
        /// 同一批数据的另一种呈现（JSON 文本）。
        /// 周计划：模板 + 星期 + 每天时间段；假日计划：时间段 + 生效门。为空时回退到 <see cref="RequestContent"/>。
        /// </summary>
        public string PlainContent { get; set; } = string.Empty;

        /// <summary>设备返回 / 结果描述</summary>
        public string ResponseContent { get; set; } = string.Empty;

        /// <summary>错误信息（下发成功时为 null）</summary>
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// 假日组下发明细（含组内各假日计划的下发明细）
    /// </summary>
    internal class HolidayIssueDetail : DoorIssueDetail
    {
        /// <summary>假日分组编号</summary>
        public string HolidayGroupNo { get; set; } = string.Empty;

        /// <summary>组内各假日计划的下发明细</summary>
        public List<HolidayPlanIssueDetail> Plans { get; } = [];
    }

    /// <summary>
    /// 假日计划下发明细（时间段 + 生效门）
    /// </summary>
    internal class HolidayPlanIssueDetail : DoorIssueDetail
    {
        /// <summary>假日计划编号</summary>
        public string HolidayPlanNo { get; set; } = string.Empty;

        /// <summary>所属假日分组编号</summary>
        public string HolidayGroupNo { get; set; } = string.Empty;
    }
}
