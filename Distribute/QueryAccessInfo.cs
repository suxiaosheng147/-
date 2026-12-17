using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.DeviceOps;
using System.Runtime.InteropServices;
using NetSDKCS;

namespace DaHuaMachineDocking.Distribute
{
    /// <summary>
    /// 设备侧信息查看：人员 / 卡 / 人脸。
    /// 与下发（SetPersonInfo / SetPersonCard / SetPersonFace）使用同一套 userId 与卡号规则，保证查到的是同一份数据。
    /// </summary>
    public static class QueryAccessInfo
    {
        private const int WaitTime = 5000;

        #region 人员

        /// <summary>
        /// 查询设备上的单个人员。
        /// </summary>
        public static PersonInfoModel QueryPerson(IntPtr loginID, string szUserId, string deviceSn, string personType, int personId)
        {
            SdkGuard.ThrowIfInvalid(loginID, "QueryAccessInfo");
            var model = new PersonInfoModel
            {
                DeviceSn = deviceSn,
                UserId = szUserId,
                PersonType = personType,
                PersonId = personId
            };

            try
            {
                bool ret = NETClient.GetOperateAccessUserService(
                    loginID,
                    new[] { szUserId },
                    out NET_ACCESS_USER_INFO[] infos,
                    out NET_EM_FAILCODE[] codes,
                    WaitTime);

                NET_ACCESS_USER_INFO info = (infos != null && infos.Length > 0) ? infos[0] : default;

                if (string.IsNullOrWhiteSpace(info.szUserID))
                {
                    model.Exists = false;
                    model.StatusText = "设备上不存在该人员";
                    if (!ret)
                        model.Error = ErrorOf(codes) ?? NETClient.GetLastError();
                    return model;
                }

                model.Exists = true;
                model.Name = info.szName ?? string.Empty;
                model.UserType = info.emUserType.ToString();
                model.UserStatus = info.nUserStatus;
                model.StatusText = info.nUserStatus == 0 ? "正常" : "冻结";
                model.Sex = info.emSex.ToString();
                model.StudentNo = info.szStudentNo ?? string.Empty;
                model.ClassInfo = info.szClassInfo ?? string.Empty;
                model.DoorNum = info.nDoorNum;
                model.TimeSectionNum = info.nTimeSectionNum;
                model.szUserTimeSections = info.szUserTimeSections;
                model.nSpecialDaysScheduleNum= info.nSpecialDaysScheduleNum;
                model.nSpecialDaysSchedule= info.nSpecialDaysSchedule;


                model.nTimeSectionNo= info.nTimeSectionNo;
                if (info.nDoors != null)
                {
                    model.Doors = info.nDoorNum > 0 && info.nDoorNum <= info.nDoors.Length
                        ? info.nDoors.Take(info.nDoorNum).ToList()
                        : info.nDoors.ToList();
                }
                model.ValidBeginTime = TryToDateTime(info.stuValidBeginTime);
                model.ValidEndTime = TryToDateTime(info.stuValidEndTime);
            }
            catch (Exception ex)
            {
                model.Exists = false;
                model.Error = ex.Message;
            }

            return model;
        }

        #endregion

        #region 人员分页查询（StartFindUserInfo / DoFindUserInfo）

        /// <summary>单页最大条数</summary>
        private const int MaxPageSize = 200;

        /// <summary>带过滤条件时的扫描上限（防止一次把设备拉爆）</summary>
        private const int MaxScanLimit = 5000;

        /// <summary>DoFindUserInfo 建议单批条数（设备返回的 nCapNum 更小时以设备为准）</summary>
        private const int FindBatchSize = 50;

        /// <summary>
        /// 查询设备上的人员列表（分页）。
        ///
        /// <para>
        /// <b>无过滤条件</b> → 设备侧真分页：<c>DoFindUserInfo</c> 的 <c>nStartNo</c> 直接定位起始序号，
        /// 只取当前页，翻到第 100 页与第 1 页开销相同；<c>Total</c> 取设备返回的 <c>nTotalCount</c>。
        /// </para>
        /// <para>
        /// <b>有过滤条件</b> → 顺序扫描到 <see cref="QueryPersonListRequest.MaxScanCount"/> 上限后内存过滤再切片：
        /// 大华 SDK 的人员查找<b>不支持</b>按姓名/类型做设备侧条件（只能按 UserID 精确找单个），
        /// 这是"能按姓名搜"与"翻页高效"不可兼得时的取舍，截断情况由 <c>Truncated</c> 告知调用方。
        /// </para>
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="request">查询条件</param>
        public static PersonListResult QueryPersonPage(IntPtr loginID, QueryPersonListRequest request)
        {
            SdkGuard.ThrowIfInvalid(loginID, "QueryAccessInfo");

            var result = new PersonListResult
            {
                DeviceSn = request.DeviceSn,
                PageIndex = Math.Max(1, request.PageIndex),
                PageSize = Math.Clamp(request.PageSize <= 0 ? 50 : request.PageSize, 1, MaxPageSize),
            };

            bool hasFilter = !string.IsNullOrWhiteSpace(request.Keyword)
                             || request.EmployeeNos is { Count: > 0 }
                             || !string.IsNullOrWhiteSpace(request.PersonType);

            try
            {
                if (!hasFilter)
                {
                    // 真分页：起始序号 = (页码 - 1) × 每页条数
                    int startNo = (result.PageIndex - 1) * result.PageSize;

                    List<NET_ACCESS_USER_INFO> page = FindUsers(loginID, startNo, result.PageSize, out int deviceTotal, out _);

                    result.Total = deviceTotal;
                    result.Items = page.Select(info => ToPersonInfoModel(info, request.DeviceSn)).ToList();

                    return result;
                }

                // 有过滤条件：顺序扫描到上限，内存过滤后再切片
                int scanLimit = Math.Clamp(
                    request.MaxScanCount <= 0 ? 1000 : request.MaxScanCount,
                    1,
                    MaxScanLimit);

                List<NET_ACCESS_USER_INFO> scanned = FindUsers(loginID, 0, scanLimit, out int total, out _);

                result.Truncated = total > scanned.Count;

                List<NET_ACCESS_USER_INFO> matched = scanned.Where(info => IsMatch(info, request)).ToList();

                result.Total = matched.Count;
                result.Items = matched
                    .Skip((result.PageIndex - 1) * result.PageSize)
                    .Take(result.PageSize)
                    .Select(info => ToPersonInfoModel(info, request.DeviceSn))
                    .ToList();

                return result;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"查询设备 {request.DeviceSn} 人员列表异常：", ex);
                return result;
            }
        }

        /// <summary>
        /// 打开一次人员查找并顺序取 <paramref name="count"/> 条（从 <paramref name="startNo"/> 起）。
        /// </summary>
        /// <param name="loginID">设备登录句柄</param>
        /// <param name="startNo">起始序号（0 起）</param>
        /// <param name="count">最多取多少条</param>
        /// <param name="total">设备侧符合条件总数（StartFindUserInfo 返回）</param>
        /// <param name="error">失败原因</param>
        private static List<NET_ACCESS_USER_INFO> FindUsers(
            IntPtr loginID,
            int startNo,
            int count,
            out int total,
            out string? error)
        {
            var items = new List<NET_ACCESS_USER_INFO>();
            total = 0;
            error = null;

            if (count <= 0)
                return items;

            var inStart = new NET_IN_USERINFO_START_FIND
            {
                dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_USERINFO_START_FIND)),
                szUserID = string.Empty,
                szPassword = string.Empty,
            };

            var outStart = new NET_OUT_USERINFO_START_FIND
            {
                dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_USERINFO_START_FIND)),
                nCapNum = Math.Min(count, FindBatchSize),
            };

            // 一次查找会话：StartFind 拿总数与句柄，DoFind 按序号取数，最后必须 Stop 释放
            IntPtr findHandle = NETClient.StartFindUserInfo(loginID, ref inStart, ref outStart, WaitTime);

            if (findHandle == IntPtr.Zero)
            {
                error = NETClient.GetLastError();
                LogHelper.Info($"设备人员查找启动失败：{error}");
                return items;
            }

            try
            {
                total = Math.Max(0, outStart.nTotalCount);

                // 设备自己声明的单批上限；0 表示不限，用建议值兜底
                int cap = outStart.nCapNum > 0 ? outStart.nCapNum : FindBatchSize;

                int remaining = count;
                int current = Math.Max(0, startNo);

                while (remaining > 0)
                {
                    // 起始序号已越过总数：没有更多数据
                    if (total > 0 && current >= total)
                        break;

                    int batch = Math.Min(remaining, cap);

                    if (!DoFindUsers(findHandle, current, batch, out List<NET_ACCESS_USER_INFO> batchItems, out error))
                        break;

                    // 防死循环：DoFind 返回成功但没取到数据时必须退出
                    // （参考 Demo 少了这个判断，设备返回 0 条时会无限循环）
                    if (batchItems.Count == 0)
                        break;

                    items.AddRange(batchItems);

                    current += batchItems.Count;
                    remaining -= batchItems.Count;

                    // 本批不足请求数 = 已到末尾
                    if (batchItems.Count < batch)
                        break;
                }

                return items;
            }
            finally
            {
                NETClient.StopFindUserInfo(findHandle);
            }
        }

        /// <summary>按起始序号取一批人员（<c>DoFindUserInfo</c>，结果需调用方自行分配非托管缓冲区）。</summary>
        private static bool DoFindUsers(
            IntPtr findHandle,
            int startNo,
            int count,
            out List<NET_ACCESS_USER_INFO> items,
            out string? error)
        {
            items = new List<NET_ACCESS_USER_INFO>();
            error = null;

            if (count <= 0)
                return true;

            // 步进必须与 SDK（x64）的 sizeof(NET_ACCESS_USER_INFO) 完全一致：
            // 一旦大小不匹配，偏移 0 的第一条仍然正确，后续每一条都会错位读到垃圾数据。
            // 大小由 csproj 里的 WINDOWS_X64 常量保证，不要删。
            int size = Marshal.SizeOf(typeof(NET_ACCESS_USER_INFO));
            IntPtr buffer = Marshal.AllocHGlobal(size * count);

            try
            {
                // 清零缓冲区，而不是 StructureToPtr：
                // NET_ACCESS_USER_INFO 含 string 字段，序列化空结构会写入空指针，SDK 回填时可能出错
                Marshal.Copy(new byte[size * count], 0, buffer, size * count);

                var inFind = new NET_IN_USERINFO_DO_FIND
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_USERINFO_DO_FIND)),
                    nStartNo = startNo,
                    nCount = count,
                };

                var outFind = new NET_OUT_USERINFO_DO_FIND
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_USERINFO_DO_FIND)),
                    nMaxNum = count,
                    pstuInfo = buffer,
                };

                if (!NETClient.DoFindUserInfo(findHandle, ref inFind, ref outFind, WaitTime))
                {
                    error = NETClient.GetLastError();
                    return false;
                }

                int returned = Math.Clamp(outFind.nRetNum, 0, count);

                for (int i = 0; i < returned; i++)
                {
                    var info = (NET_ACCESS_USER_INFO)Marshal.PtrToStructure(
                        IntPtr.Add(buffer, size * i),
                        typeof(NET_ACCESS_USER_INFO))!;

                    items.Add(info);
                }

                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        /// <summary>按请求里的过滤条件判断一条设备人员是否命中。</summary>
        private static bool IsMatch(NET_ACCESS_USER_INFO info, QueryPersonListRequest request)
        {
            string userId = info.szUserID ?? string.Empty;
            string name = info.szName ?? string.Empty;

            // 工号精确：平台工号 "10123" 对应设备侧 UserID "10123-SN001"
            if (request.EmployeeNos is { Count: > 0 })
            {
                return request.EmployeeNos.Any(no =>
                    !string.IsNullOrWhiteSpace(no)
                    && userId.StartsWith(no.Trim() + "-", StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(request.PersonType))
            {
                (string personType, _) = ParseUserId(userId);
                if (!string.Equals(personType, request.PersonType.Trim(), StringComparison.Ordinal))
                    return false;
            }

            if (!string.IsNullOrWhiteSpace(request.Keyword))
            {
                string keyword = request.Keyword.Trim();

                return userId.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                       || name.Contains(keyword, StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }

        /// <summary>
        /// 设备侧 UserID（<c>{10|20|30}{personId}-{machineSn}</c>）→（平台人员类型 01/02/03，人员 ID）。
        /// </summary>
        private static (string PersonType, int PersonId) ParseUserId(string? userId)
        {
            string value = userId?.Trim() ?? string.Empty;
            if (value.Length == 0)
                return (string.Empty, 0);

            int dash = value.IndexOf('-');
            string head = dash > 0 ? value[..dash] : value;

            if (head.Length < 3)
                return (string.Empty, 0);

            string personType = head[..2] switch
            {
                "10" => PersonTypes.Student,
                "20" => PersonTypes.Parent,
                "30" => PersonTypes.Staff,
                _ => string.Empty,
            };

            return int.TryParse(head[2..], out int personId)
                ? (personType, personId)
                : (personType, 0);
        }

        /// <summary>NET_ACCESS_USER_INFO → PersonInfoModel（字段口径与 <see cref="QueryPerson"/> 保持一致）。</summary>
        private static PersonInfoModel ToPersonInfoModel(NET_ACCESS_USER_INFO info, string deviceSn)
        {
            (string personType, int personId) = ParseUserId(info.szUserID);

            var model = new PersonInfoModel
            {
                DeviceSn = deviceSn,
                UserId = info.szUserID ?? string.Empty,
                PersonType = personType,
                PersonId = personId,
                Exists = true,
                Name = info.szName ?? string.Empty,
                UserType = info.emUserType.ToString(),
                UserStatus = info.nUserStatus,
                StatusText = info.nUserStatus == 0 ? "正常" : "冻结",
                Sex = info.emSex.ToString(),
                StudentNo = info.szStudentNo ?? string.Empty,
                ClassInfo = info.szClassInfo ?? string.Empty,
                DoorNum = info.nDoorNum,
                TimeSectionNum = info.nTimeSectionNum,
                szUserTimeSections = info.szUserTimeSections,
                nSpecialDaysScheduleNum = info.nSpecialDaysScheduleNum,
                nSpecialDaysSchedule = info.nSpecialDaysSchedule,
                nTimeSectionNo = info.nTimeSectionNo,
            };

            if (info.nDoors != null)
            {
                model.Doors = info.nDoorNum > 0 && info.nDoorNum <= info.nDoors.Length
                    ? info.nDoors.Take(info.nDoorNum).ToList()
                    : info.nDoors.ToList();
            }

            model.ValidBeginTime = TryToDateTime(info.stuValidBeginTime);
            model.ValidEndTime = TryToDateTime(info.stuValidEndTime);

            return model;
        }

        #endregion

        #region 卡

        /// <summary>
        /// 查询设备上的单张卡（入参为平台十进制卡号）。
        /// </summary>
        public static CardInfoModel QueryCard(IntPtr loginID, string platformCardNo, string deviceSn)
        {
            SdkGuard.ThrowIfInvalid(loginID, "QueryAccessInfo");
            var model = new CardInfoModel
            {
                DeviceSn = deviceSn,
                CardNo = platformCardNo
            };

            try
            {
                string deviceCardNo = CardNoConverter.ToDeviceCardNo(platformCardNo);
                model.DeviceCardNo = deviceCardNo;

                bool ret = NETClient.GetOperateAccessCardService(
                    loginID,
                    new[] { deviceCardNo },
                    out NET_ACCESS_CARD_INFO[] infos,
                    out NET_EM_FAILCODE[] codes,
                    WaitTime);

                NET_ACCESS_CARD_INFO info = (infos != null && infos.Length > 0) ? infos[0] : default;

                if (string.IsNullOrWhiteSpace(info.szCardNo))
                {
                    model.Exists = false;
                    if (!ret)
                        model.Error = ErrorOf(codes) ?? NETClient.GetLastError();
                    return model;
                }

                model.Exists = true;
                model.DeviceCardNo = info.szCardNo;
                model.CardNo = CardNoConverter.ToPlatformCardNo(info.szCardNo) ?? platformCardNo;
                model.UserId = info.szUserID ?? string.Empty;
                model.CardType = info.emType.ToString();
            }
            catch (Exception ex)
            {
                model.Exists = false;
                model.Error = ex.Message;
            }

            return model;
        }

        /// <summary>
        /// 列出设备上已有的卡（FindRecord + FindNextRecord）。
        /// </summary>
        public static List<CardInfoModel> QueryCardList(IntPtr loginID, string deviceSn, int take)
        {
            SdkGuard.ThrowIfInvalid(loginID, "QueryAccessInfo");
            var result = new List<CardInfoModel>();
            if (take <= 0) take = 200;

            IntPtr findID = IntPtr.Zero;

            try
            {
                var condition = new NET_FIND_RECORD_ACCESSCTLCARD_CONDITION
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_FIND_RECORD_ACCESSCTLCARD_CONDITION))
                };

                bool ret = NETClient.FindRecord(
                    loginID,
                    EM_NET_RECORD_TYPE.ACCESSCTLCARD,
                    condition,
                    typeof(NET_FIND_RECORD_ACCESSCTLCARD_CONDITION),
                    ref findID,
                    10000);

                if (!ret || findID == IntPtr.Zero)
                    return result;

                const int pageSize = 20;

                while (result.Count < take)
                {
                    var records = new List<object>();
                    for (int i = 0; i < pageSize; i++)
                    {
                        var record = new NET_RECORDSET_ACCESS_CTL_CARD
                        {
                            dwSize = (uint)Marshal.SizeOf(typeof(NET_RECORDSET_ACCESS_CTL_CARD))
                        };
                        records.Add(record);
                    }

                    int retNum = 0;
                    NETClient.FindNextRecord(findID, pageSize, ref retNum, ref records, typeof(NET_RECORDSET_ACCESS_CTL_CARD), 10000);

                    foreach (var obj in records)
                    {
                        var record = (NET_RECORDSET_ACCESS_CTL_CARD)obj;
                        if (string.IsNullOrWhiteSpace(record.szCardNo))
                            continue;

                        result.Add(new CardInfoModel
                        {
                            DeviceSn = deviceSn,
                            DeviceCardNo = record.szCardNo,
                            CardNo = CardNoConverter.ToPlatformCardNo(record.szCardNo),
                            UserId = record.szUserID ?? string.Empty,
                            CardType = record.emType.ToString(),
                            Status = record.emStatus.ToString(),
                            Exists = true,
                            CreateTime = TryToDateTime(record.stuCreateTime)
                        });

                        if (result.Count >= take)
                            break;
                    }

                    if (retNum <= 0 || retNum != pageSize)
                        break;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("查询设备卡列表异常：", ex);
            }
            finally
            {
                if (findID != IntPtr.Zero)
                    NETClient.FindRecordClose(findID);
            }

            return result;
        }

        #endregion

        #region 人脸

        /// <summary>
        /// 查询设备上该人员是否已有人脸（同时返回照片数量与大小）。
        /// </summary>
        public static FaceInfoModel QueryFace(IntPtr loginID, string szUserId, string deviceSn)
        {
            SdkGuard.ThrowIfInvalid(loginID, "QueryAccessInfo");
            var model = new FaceInfoModel
            {
                DeviceSn = deviceSn,
                UserId = szUserId
            };

            const int photoBufferSize = 100 * 1024;

            IntPtr pIn = IntPtr.Zero;
            IntPtr pOut = IntPtr.Zero;
            IntPtr pFaceInfo = IntPtr.Zero;
            IntPtr pFailCode = IntPtr.Zero;
            var nativeBuffers = new List<IntPtr>();

            try
            {
                // 入参
                var inParam = new NET_IN_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf<NET_IN_ACCESS_FACE_SERVICE_GET>(),
                    nUserNum = 1,
                    szUserID = new NET_IN_ACCESS_FACE_SERVICE_UserID[100]
                };
                inParam.szUserID[0] = new NET_IN_ACCESS_FACE_SERVICE_UserID { userID = szUserId };

                // 出参：人脸信息缓冲（所有 ByValArray 字段都必须初始化，否则 StructureToPtr 会失败）
                var faceInfo = CreateFaceInfoBuffer(photoBufferSize, nativeBuffers);

                int faceInfoSize = Marshal.SizeOf<NET_ACCESS_FACE_INFO>();
                pFaceInfo = Marshal.AllocHGlobal(faceInfoSize);
                Marshal.StructureToPtr(faceInfo, pFaceInfo, false);
                pFailCode = Marshal.AllocHGlobal(Marshal.SizeOf<NET_EM_FAILCODE>());

                var outParam = new NET_OUT_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf<NET_OUT_ACCESS_FACE_SERVICE_GET>(),
                    nMaxRetNum = 1,
                    pFaceInfo = pFaceInfo,
                    pFailCode = pFailCode
                };

                pIn = Marshal.AllocHGlobal(Marshal.SizeOf<NET_IN_ACCESS_FACE_SERVICE_GET>());
                pOut = Marshal.AllocHGlobal(Marshal.SizeOf<NET_OUT_ACCESS_FACE_SERVICE_GET>());
                Marshal.StructureToPtr(inParam, pIn, false);
                Marshal.StructureToPtr(outParam, pOut, false);

                bool ret = NETClient.OperateAccessFaceService(
                    loginID,
                    EM_NET_ACCESS_CTL_FACE_SERVICE.GET,
                    pIn,
                    pOut,
                    8000);

                var outResult = (NET_OUT_ACCESS_FACE_SERVICE_GET)Marshal.PtrToStructure(pOut, typeof(NET_OUT_ACCESS_FACE_SERVICE_GET));
                var result = (NET_ACCESS_FACE_INFO)Marshal.PtrToStructure(
                    outResult.pFaceInfo == IntPtr.Zero ? pFaceInfo : outResult.pFaceInfo,
                    typeof(NET_ACCESS_FACE_INFO));

                if (result.nFacePhoto > 0 || result.nFaceData > 0)
                {
                    model.Exists = true;
                    model.PhotoCount = result.nFacePhoto;
                    if (result.nOutFacePhotoLen != null)
                    {
                        model.PhotoSizes = result.nOutFacePhotoLen
                            .Take(Math.Min(result.nFacePhoto, result.nOutFacePhotoLen.Length))
                            .ToList();
                    }
                }
                else
                {
                    model.Exists = false;
                    if (!ret && outResult.pFailCode != IntPtr.Zero)
                    {
                        var failCode = (NET_EM_FAILCODE)Marshal.PtrToStructure(outResult.pFailCode, typeof(NET_EM_FAILCODE));
                        if (failCode.emCode != EM_FAILCODE.NOERROR)
                            model.Error = failCode.emCode.ToString();
                    }
                }
            }
            catch (Exception ex)
            {
                model.Exists = false;
                model.Error = ex.Message;
            }
            finally
            {
                if (pIn != IntPtr.Zero) Marshal.FreeHGlobal(pIn);
                if (pOut != IntPtr.Zero) Marshal.FreeHGlobal(pOut);
                if (pFaceInfo != IntPtr.Zero) Marshal.FreeHGlobal(pFaceInfo);
                if (pFailCode != IntPtr.Zero) Marshal.FreeHGlobal(pFailCode);
                foreach (var buffer in nativeBuffers)
                {
                    if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                }
            }

            return model;
        }

        /// <summary>
        /// 查询设备上该人员的人脸照片并取回照片字节（取第一张）。
        /// 与 QueryFace 走同一次 GET（EM_NET_ACCESS_CTL_FACE_SERVICE.GET），区别是把 pFacePhoto 的内容读出来。
        /// </summary>
        public static FacePhotoModel QueryFacePhoto(IntPtr loginID, string szUserId, string deviceSn, string personType, int personId)
        {
            SdkGuard.ThrowIfInvalid(loginID, "QueryAccessInfo");
            var model = new FacePhotoModel
            {
                DeviceSn = deviceSn,
                UserId = szUserId,
                PersonType = personType,
                PersonId = personId
            };

            const int photoBufferSize = 100 * 1024;

            IntPtr pIn = IntPtr.Zero;
            IntPtr pOut = IntPtr.Zero;
            IntPtr pFaceInfo = IntPtr.Zero;
            IntPtr pFailCode = IntPtr.Zero;
            var nativeBuffers = new List<IntPtr>();

            try
            {
                var inParam = new NET_IN_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf<NET_IN_ACCESS_FACE_SERVICE_GET>(),
                    nUserNum = 1,
                    szUserID = new NET_IN_ACCESS_FACE_SERVICE_UserID[100]
                };
                inParam.szUserID[0] = new NET_IN_ACCESS_FACE_SERVICE_UserID { userID = szUserId };

                var faceInfo = CreateFaceInfoBuffer(photoBufferSize, nativeBuffers);

                pFaceInfo = Marshal.AllocHGlobal(Marshal.SizeOf<NET_ACCESS_FACE_INFO>());
                Marshal.StructureToPtr(faceInfo, pFaceInfo, false);
                pFailCode = Marshal.AllocHGlobal(Marshal.SizeOf<NET_EM_FAILCODE>());

                var outParam = new NET_OUT_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf<NET_OUT_ACCESS_FACE_SERVICE_GET>(),
                    nMaxRetNum = 1,
                    pFaceInfo = pFaceInfo,
                    pFailCode = pFailCode
                };

                pIn = Marshal.AllocHGlobal(Marshal.SizeOf<NET_IN_ACCESS_FACE_SERVICE_GET>());
                pOut = Marshal.AllocHGlobal(Marshal.SizeOf<NET_OUT_ACCESS_FACE_SERVICE_GET>());
                Marshal.StructureToPtr(inParam, pIn, false);
                Marshal.StructureToPtr(outParam, pOut, false);

                bool ret = NETClient.OperateAccessFaceService(
                    loginID,
                    EM_NET_ACCESS_CTL_FACE_SERVICE.GET,
                    pIn,
                    pOut,
                    8000);

                var outResult = (NET_OUT_ACCESS_FACE_SERVICE_GET)Marshal.PtrToStructure(pOut, typeof(NET_OUT_ACCESS_FACE_SERVICE_GET));
                var result = (NET_ACCESS_FACE_INFO)Marshal.PtrToStructure(
                    outResult.pFaceInfo == IntPtr.Zero ? pFaceInfo : outResult.pFaceInfo,
                    typeof(NET_ACCESS_FACE_INFO));

                model.Photo = ReadFirstPhoto(ref result);
                model.Size = model.Photo.Length;
                model.Exists = model.Photo.Length > 0;

                if (!model.Exists && !ret && outResult.pFailCode != IntPtr.Zero)
                {
                    var failCode = (NET_EM_FAILCODE)Marshal.PtrToStructure(outResult.pFailCode, typeof(NET_EM_FAILCODE));
                    if (failCode.emCode != EM_FAILCODE.NOERROR)
                        model.Error = failCode.emCode.ToString();
                }
            }
            catch (Exception ex)
            {
                model.Exists = false;
                model.Error = ex.Message;
            }
            finally
            {
                if (pIn != IntPtr.Zero) Marshal.FreeHGlobal(pIn);
                if (pOut != IntPtr.Zero) Marshal.FreeHGlobal(pOut);
                if (pFaceInfo != IntPtr.Zero) Marshal.FreeHGlobal(pFaceInfo);
                if (pFailCode != IntPtr.Zero) Marshal.FreeHGlobal(pFailCode);
                foreach (var buffer in nativeBuffers)
                {
                    if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                }
            }

            return model;
        }

        /// <summary>
        /// 从人脸信息缓冲中读出第一张照片的字节；无照片时返回空数组。
        /// </summary>
        private static byte[] ReadFirstPhoto(ref NET_ACCESS_FACE_INFO info)
        {
            if (info.nFacePhoto <= 0 || info.pFacePhoto == null || info.pFacePhoto.Length == 0)
                return Array.Empty<byte>();

            IntPtr source = info.pFacePhoto[0];
            if (source == IntPtr.Zero)
                return Array.Empty<byte>();

            int length = info.nOutFacePhotoLen != null && info.nOutFacePhotoLen.Length > 0
                ? info.nOutFacePhotoLen[0]
                : 0;

            if (length <= 0)
                return Array.Empty<byte>();

            var photo = new byte[length];
            Marshal.Copy(source, photo, 0, length);
            return photo;
        }

        /// <summary>
        /// 构造 NET_ACCESS_FACE_INFO 缓冲：所有 ByValArray 字段都要给值，照片与模板缓冲需预先分配。
        /// </summary>
        private static NET_ACCESS_FACE_INFO CreateFaceInfoBuffer(int photoBufferSize, List<IntPtr> nativeBuffers)
        {
            var faceInfo = new NET_ACCESS_FACE_INFO
            {
                szUserID = string.Empty,
                szFaceData = new byte[20 * 2048],
                nFaceDataLen = new int[20],
                nFacePhoto = 0,
                nInFacePhotoLen = new int[5],
                nOutFacePhotoLen = new int[5],
                pFacePhoto = new IntPtr[5],
                nMaxFaceDataLen = new int[20],
                nRetFaceDataLen = new int[20],
                pFaceDataEx = new IntPtr[20],
                szUserIDEx = string.Empty,
                nInEigenDataLen = new int[5],
                nOutEigenDataLen = new int[5],
                pEigenData = new IntPtr[5],
                byReserved = new byte[1600 - 4 * 5]
            };

            for (int i = 0; i < 5; i++)
            {
                faceInfo.nInFacePhotoLen[i] = photoBufferSize;
                IntPtr photo = Marshal.AllocHGlobal(photoBufferSize);
                nativeBuffers.Add(photo);
                faceInfo.pFacePhoto[i] = photo;
            }

            for (int i = 0; i < 20; i++)
            {
                faceInfo.nMaxFaceDataLen[i] = 2048;
                IntPtr dataEx = Marshal.AllocHGlobal(2048);
                nativeBuffers.Add(dataEx);
                faceInfo.pFaceDataEx[i] = dataEx;
            }

            for (int i = 0; i < 5; i++)
            {
                IntPtr eigen = Marshal.AllocHGlobal(2048);
                nativeBuffers.Add(eigen);
                faceInfo.pEigenData[i] = eigen;
            }

            return faceInfo;
        }

        #endregion

        #region 工具

        private static string? ErrorOf(NET_EM_FAILCODE[]? codes)
        {
            if (codes == null || codes.Length == 0)
                return null;

            var code = codes[0].emCode;
            return code == EM_FAILCODE.NOERROR ? null : code.ToString();
        }

        private static DateTime? TryToDateTime(NET_TIME time)
        {
            try
            {
                var value = time.ToDateTime();
                return value == DateTime.MinValue ? null : value;
            }
            catch
            {
                return null;
            }
        }

        #endregion
    }
}
