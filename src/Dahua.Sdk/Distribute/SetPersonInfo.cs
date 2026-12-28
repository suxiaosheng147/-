using NetSDKCS;
using DahuaMachineDocking.Sdk.DeviceOps;
using System;
using System.Runtime.InteropServices;

namespace DahuaMachineDocking.Sdk.Distribute
{
    internal class SetPersonInfo
    {
        /// <summary>设备 <c>nTimeSectionNo</c> 数组容量。</summary>
        private const int MaxTimeSectionNo = 32;

        /// <summary>
        /// 取本次要写入的开门时段索引：优先 <see cref="PersonData.NTimeSectionNo"/>，
        /// 为空时回退为单元素 <see cref="PersonData.Door"/>，保持原有单门行为不变。
        /// </summary>
        private static (int[] Nos, int Count) ResolveTimeSectionNos(PersonData card)
        {
            var sections = card.NTimeSectionNo is { Count: > 0 }
                ? card.NTimeSectionNo
                : [card.Door];

            var count = Math.Min(sections.Count, MaxTimeSectionNo);
            var result = new int[MaxTimeSectionNo];
            for (int i = 0; i < count; i++)
            {
                result[i] = sections[i];
            }
            return (result, count);
        }

        /// <summary>
        /// 添加
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="card">下发人员信息</param>
        /// <param name="szUserID">人员 10=学生 20=职工 30=家长</param>
        /// <returns></returns>
        public static (bool lb, string erroStr) Add(IntPtr loginID, PersonData card, string szUserID)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            string failMsg = "";
            bool result = false;
            NET_ACCESS_USER_INFO m_UserInfo = new ();

            NET_TIME stime = NET_TIME.FromDateTime(DateTime.Now);
            NET_TIME etime = NET_TIME.FromDateTime(DateTime.Now.AddYears(DevicePolicy.DefaultValidityYears));
            try
            {
                m_UserInfo.szName = card.Name?.Trim() ?? string.Empty;

                m_UserInfo.szUserID = szUserID;

                var (timeSectionNos, timeSectionNum) = ResolveTimeSectionNos(card);
                m_UserInfo.nTimeSectionNum = timeSectionNum;
                m_UserInfo.nTimeSectionNo = timeSectionNos;

                if (card.HolidayGroupCode != null && card.HolidayGroupCode.Count != 0)
                {
                    m_UserInfo.nSpecialDaysScheduleNum = card.HolidayGroupCode.Count;
                    m_UserInfo.nSpecialDaysSchedule = card.HolidayGroupCode.Select(w => w).ToArray();

                }
                m_UserInfo.emUserType = EM_USER_TYPE.NORMAL;

                m_UserInfo.nUserTime =0;
                m_UserInfo.bFirstEnter = false;
                m_UserInfo.nFirstEnterDoorsNum = 0;
                m_UserInfo.szPsw = "";

                m_UserInfo.stuValidBeginTime = stime;
                m_UserInfo.stuValidEndTime = etime;
                m_UserInfo.nDoorNum = 1;
               
                NET_ACCESS_USER_INFO[] stuInArray = new NET_ACCESS_USER_INFO[1] { m_UserInfo };
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];
                result = NETClient.InsertOperateAccessUserService(loginID, stuInArray, out stuOutErrArray, 5000);

                
                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failMsg += DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode);
                        LogHelper.Info(DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode));
                    }
                }

                return (result, failMsg);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"SetPersonInfo 执行失败：{ex.Message}", ex);
                return (result, failMsg);
            }
        }

        /// <summary>
        /// 修改人员门权限：门序号 / 开门时段 / 假日计划 / 首卡权限。
        /// 设备侧没有 UPDATE 操作，这里用 INSERT 按 userID 覆盖整条用户记录。
        /// </summary>
        /// <param name="loginID">登录句柄</param>
        /// <param name="permission">门权限</param>
        /// <param name="szUserID">设备侧用户ID（前缀+人员ID-机器SN）</param>
        public static (bool lb, string erroStr) SetPermission(IntPtr loginID, PersonPermission permission, string szUserID)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            string failMsg = "";
            bool result = false;
            NET_ACCESS_USER_INFO m_UserInfo = new();

            NET_TIME stime = NET_TIME.FromDateTime(permission.ValidBeginTime ?? DateTime.Now);
            NET_TIME etime = NET_TIME.FromDateTime(permission.ValidEndTime ?? DateTime.Now.AddYears(DevicePolicy.DefaultValidityYears));

            try
            {
                m_UserInfo.szName = permission.Name?.Trim() ?? string.Empty;
                m_UserInfo.szUserID = szUserID;

                // 有权限的门序号
                var doors = permission.Doors ?? new List<int>();
                m_UserInfo.nDoorNum = doors.Count;
                m_UserInfo.nDoors = new int[32];
                for (int i = 0; i < doors.Count && i < 32; i++)
                {
                    m_UserInfo.nDoors[i] = doors[i];
                }

                // 开门时段索引（为空时沿用 [0]）
                var timeSections = (permission.TimeSections == null || permission.TimeSections.Count == 0)
                    ? new List<int> { 0 }
                    : permission.TimeSections;
                m_UserInfo.nTimeSectionNum = timeSections.Count;
                m_UserInfo.nTimeSectionNo = new int[32];
                for (int i = 0; i < timeSections.Count && i < 32; i++)
                {
                    m_UserInfo.nTimeSectionNo[i] = timeSections[i];
                }

                // 假日计划索引
                var specialDays = permission.SpecialDays ?? new List<int>();
                m_UserInfo.nSpecialDaysScheduleNum = specialDays.Count;
                m_UserInfo.nSpecialDaysSchedule = new int[128];
                for (int i = 0; i < specialDays.Count && i < 128; i++)
                {
                    m_UserInfo.nSpecialDaysSchedule[i] = specialDays[i];
                }

                // 首卡权限门
                var firstEnterDoors = permission.FirstEnterDoors ?? new List<int>();
                m_UserInfo.bFirstEnter = firstEnterDoors.Count > 0;
                m_UserInfo.nFirstEnterDoorsNum = firstEnterDoors.Count;
                m_UserInfo.nFirstEnterDoors = new int[32];
                for (int i = 0; i < firstEnterDoors.Count && i < 32; i++)
                {
                    m_UserInfo.nFirstEnterDoors[i] = firstEnterDoors[i];
                }

                // 固定项，与新增人员保持一致
                m_UserInfo.emUserType = EM_USER_TYPE.NORMAL;
                m_UserInfo.nUserTime = 0;
                m_UserInfo.szPsw = "";
                m_UserInfo.stuValidBeginTime = stime;
                m_UserInfo.stuValidEndTime = etime;

                NET_ACCESS_USER_INFO[] stuInArray = new NET_ACCESS_USER_INFO[1] { m_UserInfo };
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];
                result = NETClient.InsertOperateAccessUserService(loginID, stuInArray, out stuOutErrArray, 5000);

                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failMsg += DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode);
                    }
                }

                return (result, failMsg);
            }
            catch (Exception ex)
            {
                return (result, ex.Message);
            }
        }

        /// <summary>
        /// 添加（按门禁 Code 列表口径：多门 + 假日计划编号）
        /// </summary>
        public static (bool lb, string erroStr) AddByDoorCodes(
            IntPtr loginID, string? personName, string doorCode, IReadOnlyList<int>? holidayPeriodCode, string szUserID)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            string failMsg = "";
            bool result = false;
            NET_ACCESS_USER_INFO m_UserInfo = new();

            NET_TIME stime = NET_TIME.FromDateTime(DateTime.Now);
            NET_TIME etime = NET_TIME.FromDateTime(DateTime.Now.AddYears(DevicePolicy.DefaultValidityYears));
            try
            {
                m_UserInfo.szName = personName?.Trim() ?? string.Empty;

                m_UserInfo.szUserID = szUserID;

                

                //判断有多少个门禁

                List<string> L = doorCode.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                   .Select(s => s.Trim())
                   .ToList();
                m_UserInfo.nTimeSectionNum = L.Count;
                m_UserInfo.nTimeSectionNo = new int[32];

                for (int i = 0; i < L.Count; i++)
                {
                    int doorcode=Convert.ToInt32( L[i].Trim());
                    m_UserInfo.nTimeSectionNo[i] = doorcode;
                }

                if (holidayPeriodCode != null && holidayPeriodCode.Count != 0)
                {
                    m_UserInfo.nSpecialDaysScheduleNum = holidayPeriodCode.Count;
                    m_UserInfo.nSpecialDaysSchedule = new int[128];


                    for (int i = 0; i < holidayPeriodCode.Count; i++)
                    {
                        m_UserInfo.nSpecialDaysSchedule[i] = holidayPeriodCode[i] ;
                    }
                    

                }



                m_UserInfo.emUserType = EM_USER_TYPE.NORMAL;

                m_UserInfo.nUserTime = 0;
                m_UserInfo.bFirstEnter = false;
                m_UserInfo.nFirstEnterDoorsNum = 0;
                m_UserInfo.szPsw = "";

                m_UserInfo.stuValidBeginTime = stime;
                m_UserInfo.stuValidEndTime = etime;
                m_UserInfo.nDoorNum = 1;
                m_UserInfo.nDoors= new int[32];
                m_UserInfo.nDoors[0] = 0;
               NET_ACCESS_USER_INFO[] stuInArray = new NET_ACCESS_USER_INFO[1] { m_UserInfo };
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];
                result = NETClient.InsertOperateAccessUserService(loginID, stuInArray, out stuOutErrArray, 5000);


                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failMsg += DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode);
                        LogHelper.Info(DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode));
                    }
                }

                return (result, failMsg);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"SetPersonInfo 执行失败：{ex.Message}", ex);
                return (result, failMsg);
            }
        }


        /// <summary>
        /// 删除
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="userId">Prefix + card.webId.ToString() + "-" + sn</param>
        /// <returns></returns>
        public static (bool lb, string erroStr) Del(IntPtr loginID, string userId)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            string failMsg = "";
            bool result = false;
            try
            {
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];

                string[] InUserid = [userId];

                result = NETClient.RemoveOperateAccessUserService(loginID, InUserid, out stuOutErrArray, 3000);


                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failMsg += DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode);
                        LogHelper.Info(DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode));
                    }
                }

                return (result, failMsg);
            }
            catch (Exception)
            {

                return (result, failMsg);
            }
        }



        /// <summary>
        /// 更新
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="card">下发人员信息</param>
        /// <param name="szUserID">人员 10=学生 20=职工 30=家长</param>
        /// <returns></returns>
        public static (bool lb, string erroStr) Put(IntPtr loginID, PersonData card, string szUserID)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            string failMsg = "";
            bool result = false;
            NET_ACCESS_USER_INFO m_UserInfo = new();

            NET_TIME stime = NET_TIME.FromDateTime(DateTime.Now);
            NET_TIME etime = NET_TIME.FromDateTime(DateTime.Now.AddYears(DevicePolicy.DefaultValidityYears));
            try
            {
                m_UserInfo.szName = card.Name?.Trim() ?? string.Empty;

                m_UserInfo.szUserID = szUserID;

                var (timeSectionNos, timeSectionNum) = ResolveTimeSectionNos(card);
                m_UserInfo.nTimeSectionNum = timeSectionNum;
                m_UserInfo.nTimeSectionNo = timeSectionNos;


                m_UserInfo.emUserType = EM_USER_TYPE.NORMAL;

                m_UserInfo.nUserTime = 0;
                m_UserInfo.bFirstEnter = false;
                m_UserInfo.nFirstEnterDoorsNum = 0;
                m_UserInfo.szPsw = "";

                m_UserInfo.stuValidBeginTime = stime;
                m_UserInfo.stuValidEndTime = etime;
                m_UserInfo.nDoorNum = 1;

                NET_ACCESS_USER_INFO[] stuInArray = new NET_ACCESS_USER_INFO[1] { m_UserInfo };
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];
                result = NETClient.InsertOperateAccessUserService(loginID, stuInArray, out stuOutErrArray, 5000);


                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failMsg += DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode);
                        LogHelper.Info(DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode));
                    }
                }

                return (result, failMsg);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"SetPersonInfo 执行失败：{ex.Message}", ex);
                return (result, failMsg);
            }
        }


        /// <summary>
        /// 设置人员
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="person">下发人员信息</param>
        /// <param name="szUserID">人员 10=学生 20=职工 30=家长</param>
        /// <returns></returns>
        public static (bool lb, string erroStr) Set(IntPtr loginID, Person person, string szUserID)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            string failMsg = "";
            bool result = false;
            NET_ACCESS_USER_INFO m_UserInfo = new();

            DateTime beginTime = Convert.ToDateTime(person.BeginTime);

            DateTime endTime = Convert.ToDateTime(person.EndTime);

            NET_TIME stime = NET_TIME.FromDateTime(beginTime);
            NET_TIME etime = NET_TIME.FromDateTime(endTime);


            try
            {
                m_UserInfo.szName = person.PersonName??"";

                m_UserInfo.szUserID = szUserID;

                //m_UserInfo.nTimeSectionNum = 1;
                //m_UserInfo.nTimeSectionNo = new int[32];


                ////循环

                //m_UserInfo.nTimeSectionNo[0] =Convert.ToInt32( person.PlanTemplateNo);
                List<string> L = person.PlanTemplateNo.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                  .Select(s => s.Trim())
                  .ToList();
                m_UserInfo.nTimeSectionNum = L.Count;
                m_UserInfo.nTimeSectionNo = new int[32];

                for (int i = 0; i < L.Count; i++)
                {
                    int doorcode = Convert.ToInt32(L[i].Trim());
                    m_UserInfo.nTimeSectionNo[i] = doorcode;
                }


                if (person.HolidayGroupCode != null && person.HolidayGroupCode.Count != 0)
                {
                    m_UserInfo.nSpecialDaysScheduleNum = person.HolidayGroupCode.Count;
                    m_UserInfo.nSpecialDaysSchedule = person.HolidayGroupCode.Select(w => w).ToArray();

                }


                m_UserInfo.emUserType = EM_USER_TYPE.NORMAL;

                m_UserInfo.nUserTime = 0;
                m_UserInfo.bFirstEnter = false;
                m_UserInfo.nFirstEnterDoorsNum = 0;
                m_UserInfo.szPsw = "";

                m_UserInfo.stuValidBeginTime = stime;
                m_UserInfo.stuValidEndTime = etime;
                m_UserInfo.nDoorNum = 1;

                NET_ACCESS_USER_INFO[] stuInArray = new NET_ACCESS_USER_INFO[1] { m_UserInfo };
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];
                result = NETClient.InsertOperateAccessUserService(loginID, stuInArray, out stuOutErrArray, 5000);


                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failMsg += DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode);
                        LogHelper.Error(DevicePolicy.DescribeFailCode(stuOutErrArray[i].emCode));
                    }
                }

                return (result, failMsg);
            }
            catch (Exception ex)
            {
                LogHelper.Error("设置人员信息失败！人员编号："+ szUserID, ex);
                return (result, failMsg);
            }
        }




        /// <summary>
        /// 清空设备人员记录
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="nWaitTime"></param>
        /// <returns></returns>
        public static bool Clear(IntPtr loginID, int nWaitTime)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            bool lb = false;
            try
            {
                lb = NETClient.ClearOperateAccessUserService(loginID,5000);
                return lb;
            }
            catch (Exception)
            {

                return lb;
            }
        }

        /// <summary>
        /// 添加管理员信息
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="adminId"></param>
        /// <param name="adminName"></param>
        /// <param name="adminPwd"></param>
        /// <returns></returns>
        public static bool PostManager(IntPtr loginID, string adminId, string adminName, string adminPwd)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonInfo");
            IntPtr inPtr = IntPtr.Zero;
            IntPtr ptr = IntPtr.Zero;
            try
            {
                NET_CTRL_RECORDSET_INSERT_PARAM inParam = new NET_CTRL_RECORDSET_INSERT_PARAM();
                inParam.dwSize = (uint)Marshal.SizeOf(typeof(NET_CTRL_RECORDSET_INSERT_PARAM));//非托管类型的大小
                inParam.stuCtrlRecordSetInfo.dwSize = (uint)Marshal.SizeOf(typeof(NET_CTRL_RECORDSET_INSERT_IN));
                inParam.stuCtrlRecordSetResult.dwSize = (uint)Marshal.SizeOf(typeof(NET_CTRL_RECORDSET_INSERT_OUT));
                inParam.stuCtrlRecordSetInfo.emType = EM_NET_RECORD_TYPE.ACCESSCTLCARD;//门禁卡
                NET_RECORDSET_ACCESS_CTL_CARD cardInfo = new NET_RECORDSET_ACCESS_CTL_CARD();//实例化门禁卡
                cardInfo.dwSize = (uint)Marshal.SizeOf(typeof(NET_RECORDSET_ACCESS_CTL_CARD));
                cardInfo.szUserID = adminId;
                cardInfo.szCardName = adminName;
                cardInfo.emAuthority = EM_ACCESSCTLCARD_AUTHORITY.ADMINISTRATORS;
                cardInfo.szPsw = adminPwd;
                inPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_RECORDSET_ACCESS_CTL_CARD)));
                Marshal.StructureToPtr(cardInfo, inPtr, true);
                inParam.stuCtrlRecordSetInfo.pBuf = inPtr;
                inParam.stuCtrlRecordSetInfo.nBufLen = Marshal.SizeOf(typeof(NET_RECORDSET_ACCESS_CTL_CARD));
                ptr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_CTRL_RECORDSET_INSERT_PARAM)));
                Marshal.StructureToPtr(inParam, ptr, true);
                bool res = NETClient.ControlDevice(loginID, EM_CtrlType.RECORDSET_INSERTEX, ptr, 10000);
                inParam = (NET_CTRL_RECORDSET_INSERT_PARAM)Marshal.PtrToStructure(ptr, typeof(NET_CTRL_RECORDSET_INSERT_PARAM));
                return res;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"SetPersonInfo 失败：{ex.Message}", ex);
                //throw new Exception(ex.Message);
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(inPtr);
                Marshal.FreeHGlobal(ptr);
            }
        }
    }
}
