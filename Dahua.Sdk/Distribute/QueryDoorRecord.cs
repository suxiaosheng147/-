using DaHuaMachineDocking.Model;
using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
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

        /// <summary>平台落盘的抓拍图本地路径（无图为 null）</summary>
        public string? PicturePath { get; set; }

        /// <summary>图片外链（设备图片服务器地址 + 相对路径）</summary>
        public string? PictureUrl { get; set; }

        /// <summary>人员类型（1/2/3，由 UserID 前缀 10/20/30 解析；其它为 0）</summary>
        public int UserType { get; set; }

        /// <summary>人员编号（UserID 去掉 10/20/30 前缀）</summary>
        public string EmployeeNo { get; set; } = string.Empty;

        /// <summary>换算到现场时区后的事件时间（供去重键与 eventId 使用）</summary>
        public DateTime? EventTime { get; set; }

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

        /// <summary>设备侧事件时间文本（本地墙钟，yyyy-MM-dd HH:mm:ss），供 FromEvents 解析</summary>
        public string EventTimeText => EventTime?.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        /// <summary>
        /// 组装平台上报报文（<see cref="Events"/>）。
        /// <para>
        /// 原先由 <c>NextDoorRecord</c> 在取数时组装，现下沉到消费端按需调用：
        /// 考勤查询 / 平台同步仍走这套报文，格式保持不变。
        /// </para>
        /// </summary>
        public Events BuildEvents(string deviceSn) => new()
        {
            eventId = $"{deviceSn}_{UserType}_{EmployeeNo}_{EventTimeText}",
            data = new ExtData
            {
                ExtEventCardNo = CardNo,
                ExtEventPersonNo = EmployeeNo,
                ExtEventPicture = PicturePath,
                ExtEventPictureURL = PictureUrl,
                Time = EventTimeText,
                UserType = UserType,
                ExtEventResult = Status,
                ExtEventErrorCode = ErrorCode == 0 ? null : ErrorCode,
                ExtEventErrorMessage = ErrorCode == 0 ? null : AccessControlErrorCodes.Describe(ErrorCode),
                ExtEventOpenMethod = OpenMethod == 0 ? null : OpenMethod,
                ExtEventOpenMethodName = AccessControlOpenMethods.Describe(OpenMethod)
            },
            srcParentIndex = deviceSn,
            srcType = "大华人脸机",
            srcName = deviceSn,
            eventType = string.IsNullOrWhiteSpace(PicturePath) ? "198914" : "196893",
        };

        /// <summary>
        /// 转成实时回调同型的原始快照（<see cref="SnapEventRawInfo"/>）。
        /// <para>
        /// 对账与 OnAnalyzerData 共用 <c>AcsEventEnvelope.FromEvents</c> 构造入库实体，
        /// 那条映射的大华字段全部取自 <see cref="SnapEventRawInfo"/>；这里把设备查询记录
        /// 对应过去，使对账入库的通道号 / 卡类型 / 开门方式 / 错误码等字段与实时回调一致。
        /// 设备查询记录没有的结构体字段（PTS / 图片序号 / 人脸分值等）留默认 0。
        /// </para>
        /// </summary>
        public SnapEventRawInfo ToSnapRaw() => new()
        {
            DeviceId = DeviceSn,
            ChannelId = DoorNo,
            Status = Status,
            EventType = Direction,
            CardType = CardType,
            OpenMethod = OpenMethod,
            CardNo = CardNo,
            UserId = UserId,
            ReaderId = ReaderId,
            SnapUrl = string.IsNullOrWhiteSpace(PictureUrl) ? SnapFtpUrl : PictureUrl,
            ErrorCode = ErrorCode,
            AttendanceState = AttendanceState,
            DeviceEventId = RecNo,
            // 设备查询记录的时间已是本地墙钟文本；ParseUtcClock 按 UTC 解析，
            // UtcTime 留空避免把本地时间误当 UTC，LocalTime 用记录里的本地时间供阅读
            UtcTime = string.Empty,
            LocalTime = LocalTime,
            ClassNumber = ClassNumber,
            PhoneNumber = PhoneNumber,
            CardName = CardName,
            CitizenIdNo = CitizenIdNo,
            StructDeviceSn = StructDeviceSn,
        };
    }

    /// <summary>对账通道的一条门禁记录：只携带设备原始记录快照，组装由消费端按需进行</summary>
    public sealed class DoorRecordItem
    {
        /// <summary>设备原始记录快照（消费端据此构造入库信封 / 平台上报报文）</summary>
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


                // NET_TIME 查询条件直接下发北京时间：实测该设备按北京时间匹配 NET_TIME 查询条件，
                // 做 ToDevice(-8) 反而查不到。设备返回的 stuTime 是 UTC，读记录时再 ToLocal(+8) 转北京时间。
                LogHelper.Info($"门禁记录查询条件：start={startTime:yyyy-MM-dd HH:mm:ss}  end={endTime:yyyy-MM-dd HH:mm:ss}（北京时间，原样下发）");
                NET_FIND_RECORD_ACCESSCTLCARDREC_CONDITION_EX condition = new()
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_FIND_RECORD_ACCESSCTLCARDREC_CONDITION_EX)),
                    bTimeEnable = true,
                    stStartTime = NET_TIME.FromDateTime(startTime),
                    stEndTime = NET_TIME.FromDateTime(endTime)
                };

                object obj = condition;

                bool ret = NETClient.FindRecord(m_LoginID, EM_NET_RECORD_TYPE.ACCESSCTLCARDREC_EX, obj, typeof(NET_FIND_RECORD_ACCESSCTLCARDREC_CONDITION_EX), ref m_FindDoorRecordID, 10000);
                LogHelper.Info($"门禁记录查询 FindRecord：ret={ret}，句柄={m_FindDoorRecordID}");

                return m_FindDoorRecordID;
            }
			catch (Exception)
			{

				//throw;

                return IntPtr.Zero;
			}
        }



        /// <summary>
        /// 纯取数：分页拉取设备门禁刷卡记录，只做「下载图片 + 保存原始快照」，
        /// <b>不再组装平台报文 Events</b>，也不从 UserID 反查设备 SN（由调用方传入）。
        /// 报文由消费端按需组装（对账走信封、考勤/同步走 BuildEvents）。
        /// </summary>
        private static List<DoorRecordItem> NextDoorRecord(IntPtr m_FindDoorRecordID, IntPtr m_LoginID, string deviceSn, string photoPath, string url)
        {
            List<DoorRecordItem> outData = [];
            try
            {
                int max = 20;
                int retNum = 0;

                string datePath = DateTime.Today.ToString("yyyyMMdd");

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
                        // 不再按 bStatus 过滤：成功/失败记录都处理入库。
                        // 设备 SN 由调用方传入，不再从 szUserID 的 "-设备SN" 后缀反查；
                        // UserID 不符合 10/20/30 前缀的人员照常入库（UserType=0 / EmployeeNo 缺省），
                        // 不因脏 UserID 丢记录（对账最怕的正是"静默漏数据"）。

                        DateTime? shuaTime = null;
                        try
                        {
                            shuaTime = DeviceTime.ToLocal(info.stuTime.ToDateTime());
                        }
                        catch (Exception)
                        {
                        }

                        if (!shuaTime.HasValue)
                        {
                            continue;
                        }

                        // 下载抓拍图（图片失败不丢记录，消费端按无图处理）
                        string picturePath = string.Empty;
                        string? pictureUrl = null;
                        try
                        {
                            string photoDir = Path.Combine(photoPath, deviceSn, datePath);
                            var pic = DownloadPhoto(m_LoginID, info.szSnapFtpUrl, photoDir);
                            if (!string.IsNullOrWhiteSpace(pic.localFilePath))
                            {
                                picturePath = pic.localFilePath;
                                string relative = Common.RemoveDriveLetter(pic.localFilePath);
                                pictureUrl = url + relative.Replace(Path.DirectorySeparatorChar, '/');
                            }
                        }
                        catch (Exception ex)
                        {
                            LogHelper.Warn($"门禁记录抓拍图下载失败（设备 {deviceSn}，记录 {info.nRecNo}）：{ex.Message}");
                        }

                        // 设备 SN 用调用方传入的值；原始快照保留设备侧 UserID 原文
                        DoorRecordRawInfo raw = DoorRecordRawInfo.From(info, deviceSn);
                        raw.EventTime = shuaTime;
                        raw.PicturePath = string.IsNullOrWhiteSpace(picturePath) ? null : picturePath;
                        raw.PictureUrl = pictureUrl;

                        // 人员类型 / 编号解析（与实时回调同规则：UserID 前缀 10/20/30 → 1/2/3，
                        // 编号按 int 解析去掉前导零，保证去重键 / eventId 与实时回调一致）。
                        // UserID 可能仍带 "-设备SN" 后缀，取 '-' 前部分解析。
                        string uid = (info.szUserID ?? string.Empty).Split('-')[0];
                        int userId = 0;
                        if (uid.StartsWith("10")) { raw.UserType = 1; int.TryParse(uid[2..], out userId); }
                        else if (uid.StartsWith("20")) { raw.UserType = 2; int.TryParse(uid[2..], out userId); }
                        else if (uid.StartsWith("30")) { raw.UserType = 3; int.TryParse(uid[2..], out userId); }
                        raw.EmployeeNo = userId.ToString();

                        outData.Add(new DoorRecordItem { Raw = raw });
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
        /// <param name="deviceSn">设备 SN（由调用方传入，不再从 UserID 反查）</param>
        /// <param name="startTime"></param>
        /// <param name="endTime"></param>
        /// <returns></returns>
        public static List<Events> Query(IntPtr m_LoginID, string deviceSn, DateTime startTime, DateTime endTime,string photoPath,string url)
            => QueryWithRaw(m_LoginID, deviceSn, startTime, endTime, photoPath, url)
                .Select(item => item.Raw.BuildEvents(item.Raw.DeviceSn))
                .ToList();

        /// <summary>
        /// 查询门禁记录（同时返回设备原始记录快照：事件对账用它写事件库的 <c>Payload</c> 原始报文）
        /// </summary>
        public static List<DoorRecordItem> QueryWithRaw(IntPtr m_LoginID, string deviceSn, DateTime startTime, DateTime endTime,string photoPath,string url)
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

                return NextDoorRecord(m_FindDoorRecordID, m_LoginID, deviceSn, photoPath, url);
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
