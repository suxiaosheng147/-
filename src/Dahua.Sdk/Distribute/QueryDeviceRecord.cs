using System.Runtime.InteropServices;
using DahuaMachineDocking.Sdk.DeviceOps;
using NetSDKCS;

namespace DahuaMachineDocking.Sdk.Distribute
{
    /// <summary>设备上的报警记录（门禁报警 / 恶意开门等）。</summary>
    public sealed class AlarmRecordInfo
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>记录编号（设备侧只读）</summary>
        public int RecNo { get; set; }

        /// <summary>设备侧用户 ID（形如 10123-SN001）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>报警类型（枚举名）</summary>
        public string AlarmType { get; set; } = string.Empty;

        /// <summary>报警类型枚举原始码（入库时作为事件的次类型）</summary>
        public int AlarmTypeCode { get; set; }

        /// <summary>开门方式（仅恶意开门等事件有效）</summary>
        public string AlarmOpenMethod { get; set; } = string.Empty;

        /// <summary>设备地址</summary>
        public int DevAddress { get; set; }

        /// <summary>通道号</summary>
        public int Channel { get; set; }

        /// <summary>读卡器 ID</summary>
        public string ReaderId { get; set; } = string.Empty;

        /// <summary>报警时间（已按设备时区换算为本地时间；解析失败为 null）</summary>
        public DateTime? Time { get; set; }
    }

    /// <summary>设备日志条目（<c>CLIENT_StartQueryLog</c> / <c>CLIENT_QueryNextLog</c>）。</summary>
    public sealed class DeviceLogInfo
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>日志时间（已换算本地时间；解析失败为 null）</summary>
        public DateTime? Time { get; set; }

        /// <summary>操作账号</summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>日志类型</summary>
        public string LogType { get; set; } = string.Empty;

        /// <summary>日志正文</summary>
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// 设备侧记录查询：报警记录 + 设备日志。
    ///
    /// <para>
    /// 两套查询都参照大华 SDK 官方 Demo（<c>AccessDemo2s/QueryRecord/RecordQueryForm</c>）的用法：
    /// 报警记录走 <c>FindRecord(ACCESS_ALARMRECORD)</c> + <c>QueryRecordCount</c> + <c>FindNextRecord</c>；
    /// 设备日志走 <c>StartQueryLog</c> + <c>QueryNextLog</c> + <c>StopQueryLog</c>。
    /// </para>
    ///
    /// <para>
    /// <b>与门禁刷卡记录（<see cref="QueryDoorRecord"/>）的区别</b>：这里不做图片下载、不拼业务事件，
    /// 只把设备侧的原始记录原样返回，供"对账/排障"时比对——因此不加 <c>UserID</c> 格式约束，
    /// 脏数据也只记字段不改写（对账需要的正是"设备上到底有什么"）。
    /// </para>
    ///
    /// <para>
    /// 三条硬规则（照 Demo，也都是踩过的坑）：
    /// ① 查找句柄为 <c>IntPtr.Zero</c> 必须立刻返回——否则后面拿零句柄空转，会把"查询失败"当成"没有记录"；
    /// ② 计数/分页读取的返回值必须检查，失败要记日志（<c>FindNextRecord</c> 返回原生 BOOL，0 = 失败）；
    /// ③ 句柄一律在 <c>finally</c> 关闭，异常路径也要释放设备侧会话。
    /// </para>
    /// </summary>
    public static class QueryDeviceRecord
    {
        /// <summary>SDK 等待超时（毫秒）</summary>
        private const int WaitTime = 10000;

        /// <summary>单批读取条数</summary>
        private const int BatchSize = 20;

        #region 报警记录

        /// <summary>
        /// 查询设备上的报警记录（按时间范围）。
        /// </summary>
        /// <param name="lLoginID">设备登录句柄</param>
        /// <param name="deviceSn">设备标识（仅用于回填结果）</param>
        /// <param name="startTime">起始时间</param>
        /// <param name="endTime">结束时间</param>
        /// <returns>报警记录列表；查询失败返回已取到的部分（不会抛异常）</returns>
        public static List<AlarmRecordInfo> QueryAlarmRecords(
            IntPtr lLoginID,
            string deviceSn,
            DateTime startTime,
            DateTime endTime)
        {
            SdkGuard.ThrowIfInvalid(lLoginID, "QueryDeviceRecord");

            var list = new List<AlarmRecordInfo>();
            IntPtr findHandle = IntPtr.Zero;

            try
            {
                var condition = new NET_FIND_NET_RECORD_ACCESS_ALARMRECORD_INFO_CONDITION
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_FIND_NET_RECORD_ACCESS_ALARMRECORD_INFO_CONDITION)),
                    // 实测设备按北京时间匹配 NET_TIME 查询条件，原样下发
                    stStartTime = NET_TIME.FromDateTime(startTime),
                    stEndTime = NET_TIME.FromDateTime(endTime),
                };

                // 查询条件按结构体真实类型传递（Demo 的写法）
                object boxedCondition = condition;

                if (!NETClient.FindRecord(
                        lLoginID,
                        EM_NET_RECORD_TYPE.ACCESS_ALARMRECORD,
                        boxedCondition,
                        typeof(NET_FIND_NET_RECORD_ACCESS_ALARMRECORD_INFO_CONDITION),
                        ref findHandle,
                        WaitTime)
                    || findHandle == IntPtr.Zero)
                {
                    LogHelper.Info($"报警记录查询启动失败（{deviceSn}）：{NETClient.GetLastError()}");
                    return list;
                }

                int total = 0;
                if (!NETClient.QueryRecordCount(findHandle, ref total, 3000))
                {
                    LogHelper.Info($"报警记录计数失败（{deviceSn}）：{NETClient.GetLastError()}");
                    return list;
                }

                if (total <= 0)
                    return list;

                LogHelper.Info($"报警记录查询：设备 {deviceSn}，{startTime:yyyy-MM-dd HH:mm:ss} ~ {endTime:yyyy-MM-dd HH:mm:ss} 共 {total} 条");

                int retNum = 0;

                while (true)
                {
                    var records = new List<object>(BatchSize);
                    for (int i = 0; i < BatchSize; i++)
                    {
                        records.Add(new NET_RECORD_ACCESS_ALARMRECORD_INFO
                        {
                            dwSize = (uint)Marshal.SizeOf(typeof(NET_RECORD_ACCESS_ALARMRECORD_INFO)),
                        });
                    }

                    // 注意：NETClient.FindNextRecord 返回原生 BOOL（0 = 失败）
                    if (NETClient.FindNextRecord(
                            findHandle,
                            BatchSize,
                            ref retNum,
                            ref records,
                            typeof(NET_RECORD_ACCESS_ALARMRECORD_INFO),
                            WaitTime) == 0)
                    {
                        LogHelper.Info($"报警记录分页读取失败（{deviceSn}）：{NETClient.GetLastError()}");
                        break;
                    }

                    // 只处理实际取到的 retNum 条（列表里预置了 BatchSize 条空结构）
                    for (int i = 0; i < retNum && i < records.Count; i++)
                    {
                        var info = (NET_RECORD_ACCESS_ALARMRECORD_INFO)records[i];

                        list.Add(new AlarmRecordInfo
                        {
                            DeviceSn = deviceSn,
                            RecNo = info.nRecNo,
                            UserId = info.szUserID ?? string.Empty,
                            AlarmType = info.emAlarmType.ToString(),
                            AlarmTypeCode = (int)info.emAlarmType,
                            AlarmOpenMethod = info.emAlarmOpenMethod.ToString(),
                            DevAddress = info.nDevAddress,
                            Channel = info.nChannel,
                            ReaderId = info.szReaderID ?? string.Empty,
                            Time = ToLocalTime(info.stuTime),
                        });
                    }

                    if (retNum <= 0 || retNum < BatchSize)
                        break;
                }

                return list;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"查询报警记录异常（{deviceSn}）：", ex);
                return list;
            }
            finally
            {
                if (findHandle != IntPtr.Zero)
                {
                    NETClient.FindRecordClose(findHandle);
                }
            }
        }

        #endregion

        #region 设备日志

        /// <summary>
        /// 查询设备日志（按时间范围，最多取 <paramref name="take"/> 条）。
        /// </summary>
        /// <param name="lLoginID">设备登录句柄</param>
        /// <param name="deviceSn">设备标识（仅用于回填结果）</param>
        /// <param name="startTime">起始时间</param>
        /// <param name="endTime">结束时间</param>
        /// <param name="take">最多返回条数（1~1000，默认 200）</param>
        public static List<DeviceLogInfo> QueryDeviceLogs(
            IntPtr lLoginID,
            string deviceSn,
            DateTime startTime,
            DateTime endTime,
            int take = 200)
        {
            SdkGuard.ThrowIfInvalid(lLoginID, "QueryDeviceRecord");

            var list = new List<DeviceLogInfo>();
            IntPtr logHandle = IntPtr.Zero;

            try
            {
                take = Math.Clamp(take <= 0 ? 200 : take, 1, 1000);

                var inStart = new NET_IN_START_QUERYLOG
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_START_QUERYLOG)),
                    emLogType = EM_LOG_QUERY_TYPE.ALL,
                    stuStartTime = NET_TIME.FromDateTime(startTime),
                    stuEndTime = NET_TIME.FromDateTime(endTime),
                };

                var outStart = new NET_OUT_START_QUERYLOG
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_START_QUERYLOG)),
                };

                logHandle = NETClient.StartQueryLog(lLoginID, ref inStart, ref outStart, 5000);

                if (logHandle == IntPtr.Zero)
                {
                    LogHelper.Info($"设备日志查询启动失败（{deviceSn}）：{NETClient.GetLastError()}");
                    return list;
                }

                const int batch = 50;
                int size = Marshal.SizeOf(typeof(NET_LOG_INFO));

                while (list.Count < take)
                {
                    IntPtr buffer = Marshal.AllocHGlobal(size * batch);

                    try
                    {
                        // 清零：NET_LOG_INFO 含 string 字段，写空结构会留下空指针
                        Marshal.Copy(new byte[size * batch], 0, buffer, size * batch);

                        var inNext = new NET_IN_QUERYNEXTLOG
                        {
                            dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_QUERYNEXTLOG)),
                            nGetCount = batch,
                        };

                        var outNext = new NET_OUT_QUERYNEXTLOG
                        {
                            dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_QUERYNEXTLOG)),
                            nMaxCount = batch,
                            pstuLogInfo = buffer,
                        };

                        if (!NETClient.QueryNextLog(logHandle, ref inNext, ref outNext, 5000))
                        {
                            LogHelper.Info($"设备日志分页读取失败（{deviceSn}）：{NETClient.GetLastError()}");
                            break;
                        }

                        int returned = Math.Clamp(outNext.nRetCount, 0, batch);

                        // 取不到数据必须退出：否则 while 里 list.Count 不增长会死循环
                        if (returned == 0)
                            break;

                        for (int i = 0; i < returned && list.Count < take; i++)
                        {
                            var info = (NET_LOG_INFO)Marshal.PtrToStructure(
                                IntPtr.Add(buffer, size * i),
                                typeof(NET_LOG_INFO))!;

                            list.Add(new DeviceLogInfo
                            {
                                DeviceSn = deviceSn,
                                Time = ToLocalTime(info.stuTime),
                                UserName = info.szUserName ?? string.Empty,
                                LogType = info.szLogType ?? string.Empty,
                                Message = info.stuLogMsg.szLogMessage ?? string.Empty,
                            });
                        }

                        if (returned < batch)
                            break;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }

                return list;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"查询设备日志异常（{deviceSn}）：", ex);
                return list;
            }
            finally
            {
                if (logHandle != IntPtr.Zero)
                {
                    NETClient.StopQueryLog(logHandle);
                }
            }
        }

        #endregion

        #region 内部工具

        /// <summary>
        /// 设备时间字段 → 平台时间；解析失败返回 <c>null</c>（不让一条脏记录打断整批）。
        /// <para>
        /// 实测报警记录 / 设备日志的 <c>stuTime</c> 本身就是本地时间（北京时间），
        /// 不能再经 <c>DeviceTime.ToLocal(+8)</c>；否则入库时间会多 8 小时（例如当前 13:40 入库成 19:40）。
        /// </para>
        /// </summary>
        private static DateTime? ToLocalTime(NET_TIME time)
        {
            try
            {
                return time.ToDateTime();
            }
            catch (Exception)
            {
                return null;
            }
        }

        #endregion
    }
}
