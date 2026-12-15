using DaHuaMachineDocking.Model;
using DahuaMachineDocking.WebApi.DeviceOps;
using ISUPSDK.NETCore.Model;
using NetSDKCS;
using System.Runtime.InteropServices;
using System.Security.Policy;
using System.Text;

namespace DaHuaMachineDocking.Distribute
{
    /// <summary>
    /// 设备门禁刷卡记录的结构体快照（<c>NET_RECORDSET_ACCESS_CTL_CARDREC</c> 投影）。
    ///
    /// <para>
    /// 对账通道拿不到 SDK 实时回调的 <c>NET_DEV_EVENT_ACCESS_CTL_INFO</c>，
    /// 这条设备查询返回的记录就是它的"原始报文"，序列化后写进事件库 <c>Payload</c> 列。
    /// 明确<b>不落库</b>：<c>szPwd</c>（开门密码）、<c>byReserved1</c>（对齐字节）。
    /// </para>
    /// </summary>
    public sealed class DoorRecordRawInfo
    {
        /// <summary>设备标识（由记录里的 <c>szUserID</c> 后缀解析出来的设备 SN）</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>记录编号（<c>nRecNo</c>）</summary>
        public int RecNo { get; set; }

        /// <summary>卡号（<c>szCardNo</c>，设备原文）</summary>
        public string CardNo { get; set; } = string.Empty;

        /// <summary>设备侧用户 ID（<c>szUserID</c> 原文，含 <c>-设备SN</c> 后缀）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>开门方式（<c>emMethod</c>）</summary>
        public int OpenMethod { get; set; }

        /// <summary>刷卡结果（<c>bStatus</c>）</summary>
        public bool Status { get; set; }

        /// <summary>门号（<c>nDoor</c>）</summary>
        public int DoorNo { get; set; }

        /// <summary>读卡器编号（<c>nReaderID</c>）</summary>
        public int ReaderNo { get; set; }

        /// <summary>读卡器 ID（<c>szReaderID</c>）</summary>
        public string ReaderId { get; set; } = string.Empty;

        /// <summary>卡类型（<c>emCardType</c>）</summary>
        public int CardType { get; set; }

        /// <summary>开门操作码（<c>nErrorCode</c>）</summary>
        public int ErrorCode { get; set; }

        /// <summary>考勤状态（<c>emAttendanceState</c>）</summary>
        public int AttendanceState { get; set; }

        /// <summary>进出方向（<c>emDirection</c>）</summary>
        public int Direction { get; set; }

        /// <summary>抓图张数（<c>nNumbers</c>）</summary>
        public int PictureCount { get; set; }

        /// <summary>设备抓拍图地址（<c>szSnapFtpUrl</c>）</summary>
        public string SnapFtpUrl { get; set; } = string.Empty;

        /// <summary>设备人脸图地址（<c>szSnapFaceURL</c>）</summary>
        public string SnapFaceUrl { get; set; } = string.Empty;

        /// <summary>记录地址（<c>szRecordURL</c>）</summary>
        public string RecordUrl { get; set; } = string.Empty;

        /// <summary>设备记录的刷卡时间（<c>stuTime</c>，设备墙钟原文）</summary>
        public string DeviceTime { get; set; } = string.Empty;

        /// <summary>换算到现场时区的刷卡时间</summary>
        public string LocalTime { get; set; } = string.Empty;

        /// <summary>班级（<c>szClassNumber</c>）</summary>
        public string ClassNumber { get; set; } = string.Empty;

        /// <summary>电话（<c>szPhoneNumber</c>）</summary>
        public string PhoneNumber { get; set; } = string.Empty;

        /// <summary>卡命名（<c>szCardName</c>）</summary>
        public string CardName { get; set; } = string.Empty;

        /// <summary>证号（<c>szCitizenIDNo</c>）</summary>
        public string CitizenIdNo { get; set; } = string.Empty;

        /// <summary>结构体里的设备序列号（<c>szSN</c>）</summary>
        public string StructDeviceSn { get; set; } = string.Empty;

        /// <summary>从 SDK 结构体提取快照（<paramref name="deviceSn"/> 为解析出的设备 SN）</summary>
        public static DoorRecordRawInfo From(NET_RECORDSET_ACCESS_CTL_CARDREC info, string deviceSn)
        {
            string deviceTime = string.Empty;
            string localTime = string.Empty;

            try
            {
                var time = info.stuTime.ToDateTime();
                deviceTime = time.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                localTime = DahuaMachineDocking.WebApi.DeviceOps.DeviceTime.ToLocal(time)
                    .ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                // 设备时间解析失败不影响记录入库，时间字段留空
            }

            return new DoorRecordRawInfo
            {
                DeviceSn = deviceSn ?? string.Empty,
                RecNo = info.nRecNo,
                CardNo = info.szCardNo ?? string.Empty,
                UserId = info.szUserID ?? string.Empty,
                OpenMethod = (int)info.emMethod,
                Status = info.bStatus,
                DoorNo = info.nDoor,
                ReaderNo = info.nReaderID,
                ReaderId = info.szReaderID ?? string.Empty,
                CardType = (int)info.emCardType,
                ErrorCode = info.nErrorCode,
                AttendanceState = (int)info.emAttendanceState,
                Direction = (int)info.emDirection,
                PictureCount = info.nNumbers,
                SnapFtpUrl = info.szSnapFtpUrl ?? string.Empty,
                SnapFaceUrl = info.szSnapFaceURL ?? string.Empty,
                RecordUrl = info.szRecordURL ?? string.Empty,
                DeviceTime = deviceTime,
                LocalTime = localTime,
                ClassNumber = info.szClassNumber ?? string.Empty,
                PhoneNumber = info.szPhoneNumber ?? string.Empty,
                CardName = info.szCardName ?? string.Empty,
                CitizenIdNo = info.szCitizenIDNo ?? string.Empty,
                StructDeviceSn = info.szSN ?? string.Empty,
            };
        }
    }

    /// <summary>对账通道的一条门禁记录：组装好的 <c>Events</c> + 设备原始记录快照</summary>
    public sealed class DoorRecordItem
    {
        /// <summary>组装好的平台事件报文</summary>
        public Events Events { get; set; } = new();

        /// <summary>设备原始记录快照（写进事件库 <c>Payload</c>）</summary>
        public DoorRecordRawInfo Raw { get; set; } = new();
    }

    internal class QueryDoorRecord
    {

        
        /// <summary>
        /// 开始查询门禁记录
        /// </summary>
        /// <param name="m_LoginID"></param>
        /// <param name="startTime">本次开始时间</param>
        /// <param name="endTime">本次结束时间</param>
        /// <returns></returns>
        private static  IntPtr Start(IntPtr m_LoginID, DateTime startTime, DateTime endTime)
        {
			try
			{
                IntPtr m_FindDoorRecordID = IntPtr.Zero;


                NET_FIND_RECORD_ACCESSCTLCARDREC_CONDITION_EX condition = new()
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_FIND_RECORD_ACCESSCTLCARDREC_CONDITION_EX)),
                    bTimeEnable = true,

                    stStartTime = NET_TIME.FromDateTime(startTime/*.AddHours(-8)*/),
                    stEndTime = NET_TIME.FromDateTime(endTime/*.AddHours(8)*/)
                };

                object obj = condition;

                bool ret = NETClient.FindRecord(m_LoginID, EM_NET_RECORD_TYPE.ACCESSCTLCARDREC_EX, obj, typeof(NET_FIND_RECORD_ACCESSCTLCARDREC_CONDITION_EX), ref m_FindDoorRecordID, 10000);

                return m_FindDoorRecordID;
            }
			catch (Exception)
			{

				//throw;

                return IntPtr.Zero;
			}
        }



        private static List<DoorRecordItem> NextDoorRecord(IntPtr m_FindDoorRecordID, IntPtr m_LoginID, string photoPath, string url)
        {
            List<DoorRecordItem> outData = [];
            try
            {
                int max = 20;
                int retNum = 0;

                string datePath = DateTime.Today.ToString("yyyyMMdd");
                string ExtEventPicture = string.Empty;
                string fileNameWithoutExt = string.Empty;

                while (true)
                {
                    List<object> ls = [];

                    for (int i = 0; i < max; i++)
                    {
                        NET_RECORDSET_ACCESS_CTL_CARDREC cardrec = new();
                        cardrec.dwSize = (uint)Marshal.SizeOf(typeof(NET_RECORDSET_ACCESS_CTL_CARDREC));
                        ls.Add(cardrec);
                    }

                    // 参考 Demo：分页读取失败要显式判断并记日志——
                    // 不检查返回值时，"设备侧读失败"与"已经读完"无法区分，排查时看不到任何原因。
                    // 注意 NETClient.FindNextRecord 返回原生 BOOL（0 = 失败），不是 C# bool。
                    if (NETClient.FindNextRecord(m_FindDoorRecordID, max, ref retNum, ref ls, typeof(NET_RECORDSET_ACCESS_CTL_CARDREC), 10000) == 0)
                    {
                        LogHelper.Info($"门禁记录分页读取失败，本轮结束：{NETClient.GetLastError()}");
                        break;
                    }

                    // 只处理实际取到的 retNum 条：ls 里预置了 max 条默认结构，
                    // 遍历全部会让未填充的空记录也走一遍
                    for (int index = 0; index < retNum && index < ls.Count; index++)
                    {
                        NET_RECORDSET_ACCESS_CTL_CARDREC info = (NET_RECORDSET_ACCESS_CTL_CARDREC)ls[index];
                        if (info.bStatus)
                        {
                            // 设备侧 UserID 约定是 {10|20|30}{personId}-{设备SN}；
                            // 人工在设备上加的人员、其它渠道下发的人员可能不符合该格式。
                            // 跳过并记日志，而不是让 Split 越界抛异常——
                            // 一条脏数据不该中断整轮对账（对账最怕的正是"静默漏数据"）。
                            string[] snArr = (info.szUserID ?? string.Empty).Split('-');

                            if (snArr.Length < 2 || string.IsNullOrWhiteSpace(snArr[0]) || string.IsNullOrWhiteSpace(snArr[1]))
                            {
                                LogHelper.Info($"跳过一条 UserID 不符合约定格式的门禁记录：{info.szUserID}");
                                continue;
                            }

                            // 原始报文快照必须在 szUserID 被就地截断前取：
                            // 设备侧原文含 "-设备SN" 后缀，那是判断该记录归属设备的唯一线索
                            DoorRecordRawInfo raw = DoorRecordRawInfo.From(info, snArr[1]);

                            info.szUserID = snArr[0];
                            var sn = snArr[1];
                            DateTime? shuaTime = null;
                            try
                            {
                                shuaTime = DeviceTime.ToLocal(info.stuTime.ToDateTime());
                            }
                            catch (Exception)
                            {
                            }

                            if (shuaTime.HasValue)
                            {
                                
                                string photoPath1 = Path.Combine(photoPath, sn, datePath);
                                var path = DownloadPhoto(m_LoginID, info.szSnapFtpUrl, photoPath1);

                                ExtEventPicture = path.localFilePath;
                                fileNameWithoutExt = path.fileNameWithoutExt;
                                string eventId = string.Empty;
                                string userid = string.Empty;
                                int UserType = 0;
                                string eventType = info.emMethod.ToString();

                                if (!string.IsNullOrEmpty(info.szUserID))
                                {
                                    if (info.szUserID.StartsWith("10"))
                                    {
                                        userid = info.szUserID.Substring(2);
                                        UserType = 1;
                                    }
                                    else if (info.szUserID.StartsWith("20"))
                                    {
                                        userid = info.szUserID.Substring(2);
                                        UserType = 2;
                                    }
                                    else if (info.szUserID.StartsWith("30"))
                                    {
                                        userid = info.szUserID.Substring(2);
                                        UserType = 3;
                                    }
                                }
                                 eventId = $"{sn}_{UserType}_{userid}_{shuaTime:yyyyMMddHHmmss}";

                                
                                string relativePath = Common.RemoveDriveLetter(ExtEventPicture);
                                string url1 = url + relativePath.Replace(Path.DirectorySeparatorChar, '/');

                                Events events = new()
                                {
                                    eventId = eventId,
                                    data = new ExtData()
                                    {
                                        ExtEventCardNo = info.szCardNo,
                                        ExtEventPersonNo = userid,
                                        ExtEventPicture = ExtEventPicture,
                                        ExtEventPictureURL = url1,
                                        Time = shuaTime.Value.ToString("yyyy-MM-dd HH:mm:ss"),
                                        UserType = UserType
                                    },
                                    srcParentIndex = sn,
                                    srcType = "大华人脸机",
                                    srcName = sn,
                                    eventType = string.IsNullOrWhiteSpace(ExtEventPicture) ? "198914" : "196893",
                                };

                                outData.Add(new DoorRecordItem { Events = events, Raw = raw });
                            }
                        }
                    }

                    if (retNum <= 0)
                    {
                        break;
                    }

                    if (max != retNum)
                    {
                        break;
                    }
                }

                return outData;
            }
            catch (Exception ex)
            {
                LogHelper.Error("查询门禁记录失败：", ex);
                return outData;
            }
        }



        /// <summary>
        /// 查询门禁记录（只取平台事件报文，调用方不关心设备原始记录时用这个）
        /// </summary>
        /// <param name="m_LoginID"></param>
        /// <param name="startTime"></param>
        /// <param name="endTime"></param>
        /// <returns></returns>
        public static List<Events> Query(IntPtr m_LoginID, DateTime startTime, DateTime endTime,string photoPath,string url)
            => QueryWithRaw(m_LoginID, startTime, endTime, photoPath, url)
                .Select(item => item.Events)
                .ToList();

        /// <summary>
        /// 查询门禁记录（同时返回设备原始记录快照：事件对账用它写事件库的 <c>Payload</c> 原始报文）
        /// </summary>
        public static List<DoorRecordItem> QueryWithRaw(IntPtr m_LoginID, DateTime startTime, DateTime endTime,string photoPath,string url)
        {
            SdkGuard.ThrowIfInvalid(m_LoginID, "QueryDoorRecord");

            IntPtr m_FindDoorRecordID = Start(m_LoginID, startTime, endTime);

            // 参考 Demo：StartFind 失败必须显式判断。
            // 否则后面拿 Zero 句柄去 QueryRecordCount 必然失败、nCount 留在 0，
            // 最终被当成"设备上没有记录"——对账会就此静默漏数据。
            if (m_FindDoorRecordID == IntPtr.Zero)
            {
                LogHelper.Info($"门禁记录查询启动失败（{startTime:yyyy-MM-dd HH:mm:ss} ~ {endTime:yyyy-MM-dd HH:mm:ss}）：{NETClient.GetLastError()}");
                return [];
            }

            try
            {
                int nCount = 0;

                // 参考 Demo：计数失败与"没有记录"必须区分开
                if (!NETClient.QueryRecordCount(m_FindDoorRecordID, ref nCount, 3000))
                {
                    LogHelper.Info($"门禁记录计数失败：{NETClient.GetLastError()}");
                    return [];
                }

                if (nCount <= 0)
                    return [];

                return NextDoorRecord(m_FindDoorRecordID, m_LoginID, photoPath, url);
            }
            catch (Exception ex)
            {
                LogHelper.Error("查询门禁记录异常：", ex);
                return [];
            }
            finally
            {
                // 统一在这里关：异常路径也要释放设备侧的查找会话，否则句柄泄漏
                NETClient.FindRecordClose(m_FindDoorRecordID);
            }
        }



       
        /// <summary>
        /// 【内存模式】下载门禁图片
        /// </summary>
        /// <param name="lLoginID">登录句柄</param>
        /// <param name="remoteFileName">设备上的图片文件名（从事件/查询获取）</param>
        /// <param name="photoPath">本地保存目录</param>
        /// <returns>localFilePath</returns>
        public static (string fileNameWithoutExt,string localFilePath) DownloadPhoto(IntPtr lLoginID, string remoteFileName, string photoPath)
        {
            // 入参校验
            if (lLoginID == IntPtr.Zero || string.IsNullOrWhiteSpace(remoteFileName) || string.IsNullOrWhiteSpace(photoPath))
            {
                LogHelper.Error("下载图片失败：参数无效");
                return ("","");
            }

            // 自动创建保存目录
            if (!Directory.Exists(photoPath))
            {
                Directory.CreateDirectory(photoPath);
            }

            // 文件名处理
            string fileNameWithoutExt = Path.GetFileNameWithoutExtension(remoteFileName); //文件名
            string localFilePath = Path.Combine(photoPath, $"{fileNameWithoutExt}.jpg"); //要存储的全部路径

            
            IntPtr pFileName = IntPtr.Zero;
            IntPtr pFileBuffer = IntPtr.Zero;

            try
            {
                
                NET_IN_DOWNLOAD_REMOTE_FILE inParam = new NET_IN_DOWNLOAD_REMOTE_FILE();
                inParam.dwSize = (uint)Marshal.SizeOf(inParam);
                pFileName = Marshal.StringToHGlobalAnsi(remoteFileName);
                inParam.pszFileName = pFileName;
                inParam.pszFileDst = IntPtr.Zero; // 内存模式必须为0

                
                NET_OUT_DOWNLOAD_REMOTE_FILE outParam = new NET_OUT_DOWNLOAD_REMOTE_FILE();
                outParam.dwSize = (uint)Marshal.SizeOf(outParam);
                outParam.byReserved = new byte[4];

                int bufferSize = 1024 * 1024 * 5;
                pFileBuffer = Marshal.AllocHGlobal(bufferSize);
                outParam.pstFileBuf = pFileBuffer;
                outParam.dwMaxFileBufLen = (uint)bufferSize;

               
                bool success = NETClient.DownloadRemoteFile(lLoginID, ref inParam, ref outParam, 10000);

                
                if (!success || outParam.dwRetFileBufLen <= 0)
                {
                    string errorCode = NETClient.GetLastError(); 
                    LogHelper.Error($"下载图片失败：SDK调用失败，错误码：{errorCode:X8}");
                    return ("", "");
                }

                
                byte[] fileData = new byte[outParam.dwRetFileBufLen];
                Marshal.Copy(outParam.pstFileBuf, fileData, 0, (int)outParam.dwRetFileBufLen);

                // 写入本地文件
                File.WriteAllBytes(localFilePath, fileData);

                LogHelper.Error($"图片下载成功：{localFilePath}");
                return (fileNameWithoutExt, localFilePath);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"下载图片异常：{ex.Message}");
                return ("", "");
            }
            finally
            {
                // 【关键】无论成功失败，必须释放非托管内存，防止内存泄漏
                if (pFileName != IntPtr.Zero)
                    Marshal.FreeHGlobal(pFileName);
                if (pFileBuffer != IntPtr.Zero)
                    Marshal.FreeHGlobal(pFileBuffer);
            }
        }

    }
}
