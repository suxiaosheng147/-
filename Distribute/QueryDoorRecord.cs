using DaHuaMachineDocking.Model;
using DahuaMachineDocking.WebApi.DeviceOps;
using ISUPSDK.NETCore.Model;
using NetSDKCS;
using System.Runtime.InteropServices;
using System.Security.Policy;
using System.Text;

namespace DaHuaMachineDocking.Distribute
{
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



        private static List<Events> NextDoorRecord(IntPtr m_FindDoorRecordID, IntPtr m_LoginID, string photoPath, string url)
        {
            List<Events> outData = [];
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

                    NETClient.FindNextRecord(m_FindDoorRecordID, max, ref retNum, ref ls, typeof(NET_RECORDSET_ACCESS_CTL_CARDREC), 10000);

                    foreach (var obj in ls)
                    {
                        NET_RECORDSET_ACCESS_CTL_CARDREC info = (NET_RECORDSET_ACCESS_CTL_CARDREC)obj;
                        if (info.bStatus)
                        {
                            string[] snArr = info.szUserID.Split('-');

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

                                outData.Add(events);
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

                NETClient.FindRecordClose(m_FindDoorRecordID);
                return outData;
            }
            catch (Exception ex)
            {
                LogHelper.Error("查询失败", ex);
                return outData;
            }
        }



        /// <summary>
        /// 查询门禁记录
        /// </summary>
        /// <param name="m_LoginID"></param>
        /// <param name="startTime"></param>
        /// <param name="endTime"></param>
        /// <returns></returns>
        public static List<Events> Query(IntPtr m_LoginID, DateTime startTime, DateTime endTime,string photoPath,string url)
        {
            SdkGuard.ThrowIfInvalid(m_LoginID, "QueryDoorRecord");
            try
            {
                IntPtr m_FindDoorRecordID = Start(m_LoginID, startTime, endTime);

                int nCount = 0;
                NETClient.QueryRecordCount(m_FindDoorRecordID, ref nCount, 3000);

                var data = new List<Events>();
                if (nCount!=0)
                {
                    data = NextDoorRecord(m_FindDoorRecordID, m_LoginID, photoPath, url);

                }
                else
                {
                    NETClient.FindRecordClose(m_FindDoorRecordID);

                }
                return data;
            }
            catch (Exception)
            {

                return [];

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
