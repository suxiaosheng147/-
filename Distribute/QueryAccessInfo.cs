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
