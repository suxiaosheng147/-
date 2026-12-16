using NetSDKCS;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DaHuaMachineDocking.Distribute
{
    internal class SetPersonFace
    {
        /// <summary>
        /// 添加人脸
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="szUserId"></param>
        /// <param name="url"></param>
        /// <returns></returns>
        public static async Task<(bool Success, string ErrorMessage)> AddFaceAsync(IntPtr loginID, string szUserId, string url)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonFace");
            string ErrorMessage = string.Empty;
            byte[] imageData = await DownloadAndCompressImageTo90KbAsync(url);
            
            if (imageData == null)
            {
                return (false, "相片获取失败");
            }

            var data = AddFace(loginID, szUserId, imageData);

            if (!data.Success)
            {
                var failcode = data.failcode;

                if (failcode.emCode == EM_FAILCODE.NOERROR)
                {
                    ErrorMessage = NETClient.GetLastError();
                    //LogHelper.Error(ErrorMessage);
                }
                else
                {

                    switch (failcode.emCode)
                    {
                        
                        case EM_FAILCODE.PHOTO_EXIST:

                            var delData= Delete(loginID, szUserId);

                            if (delData.Success)
                            {
                                data = AddFace(loginID, szUserId, imageData);
                            }
                            break;
                        default:
                            break;
                    }
                    if (!data.Success)
                    {
                        ErrorMessage = GetFailCodeMsg(failcode.emCode);
                        LogHelper.Error(ErrorMessage);
                    }
                }
            }


            return (data.Success, ErrorMessage);
        }


        /// <summary>
        /// 添加人脸
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="szUserId"></param>
        /// <param name="imageData"></param>
        /// <returns></returns>
        private static (NET_EM_FAILCODE failcode,bool Success) AddFace(IntPtr loginID, string szUserId, byte[] imageData)
        {
            IntPtr pInParam = IntPtr.Zero;
            IntPtr pOutParam = IntPtr.Zero;
            var failcode=new NET_EM_FAILCODE();

            var result = false;
            try
            {

                NET_IN_ACCESS_FACE_SERVICE_INSERT stuFaceInsertIn = new();
                stuFaceInsertIn.dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_ACCESS_FACE_SERVICE_INSERT));
                stuFaceInsertIn.nFaceInfoNum = 1;
                stuFaceInsertIn.pFaceInfo = IntPtr.Zero;
                stuFaceInsertIn.pFaceInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_ACCESS_FACE_INFO)));


                NET_ACCESS_FACE_INFO stuFaceInfo = new();
                stuFaceInfo.szUserID = szUserId;
                stuFaceInfo.nFacePhoto = 1;
                stuFaceInfo.nInFacePhotoLen = new int[5];
                stuFaceInfo.nOutFacePhotoLen = new int[5];
                stuFaceInfo.nInFacePhotoLen[0] = stuFaceInfo.nOutFacePhotoLen[0] = imageData.Length;
                stuFaceInfo.pFacePhoto = new IntPtr[5];
                stuFaceInfo.pFacePhoto[0] = Marshal.AllocHGlobal(stuFaceInfo.nInFacePhotoLen[0]);
                Marshal.Copy(imageData, 0, stuFaceInfo.pFacePhoto[0], stuFaceInfo.nInFacePhotoLen[0]);

                Marshal.StructureToPtr(stuFaceInfo, stuFaceInsertIn.pFaceInfo, true);


                NET_OUT_ACCESS_FACE_SERVICE_INSERT stuFaceInsertOut = new NET_OUT_ACCESS_FACE_SERVICE_INSERT();
                stuFaceInsertOut.dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_ACCESS_FACE_SERVICE_INSERT));
                stuFaceInsertOut.nMaxRetNum = 1;
                stuFaceInsertOut.pFailCode = IntPtr.Zero;
                stuFaceInsertOut.pFailCode = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_EM_FAILCODE)));

                NET_EM_FAILCODE stuFailCodeR = new();
                Marshal.StructureToPtr(stuFailCodeR, stuFaceInsertOut.pFailCode, true);


                pInParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_IN_ACCESS_FACE_SERVICE_INSERT)));
                Marshal.StructureToPtr(stuFaceInsertIn, pInParam, true);

                pOutParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_OUT_ACCESS_FACE_SERVICE_INSERT)));
                Marshal.StructureToPtr(stuFaceInsertOut, pOutParam, true);


                result = NETClient.OperateAccessFaceService(loginID, EM_NET_ACCESS_CTL_FACE_SERVICE.INSERT, pInParam, pOutParam, 5000);

                if (!result)
                {

                    var faceinfo = (NET_OUT_ACCESS_FACE_SERVICE_INSERT)Marshal.PtrToStructure(pOutParam, typeof(NET_OUT_ACCESS_FACE_SERVICE_INSERT));

                    failcode = (NET_EM_FAILCODE)Marshal.PtrToStructure(faceinfo.pFailCode, typeof(NET_EM_FAILCODE));
                    
                }

                return (failcode, result);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"SetPersonFace 执行失败：{ex.Message}", ex);
                return (failcode, result);
            }
            finally
            {

                if (pInParam != IntPtr.Zero) Marshal.FreeHGlobal(pInParam);
                if (pOutParam != IntPtr.Zero) Marshal.FreeHGlobal(pOutParam);

            }

        }

        private static string GetFailCodeMsg(EM_FAILCODE em)
        {
            string failMsg = "";
            switch (em)
            {
                case EM_FAILCODE.NOERROR:
                    break;
                case EM_FAILCODE.UNKNOWN:
                    failMsg = "UNKNOWN(未知错误)";
                    break;
                case EM_FAILCODE.INVALID_PARAM:
                    failMsg = "INVALID_PARAM(参数错误)";
                    break;
                case EM_FAILCODE.INVALID_PASSWORD:
                    failMsg = "INVALID_PASSWORD(无效密码)";
                    break;
                case EM_FAILCODE.INVALID_FP:
                    failMsg = "INVALID_FP(无效指纹数据)";
                    break;
                case EM_FAILCODE.INVALID_FACE:
                    failMsg = "INVALID_FACE(无效人脸数据)";
                    break;
                case EM_FAILCODE.INVALID_CARD:
                    failMsg = "INVALID_CARD(无效卡数据)";
                    break;
                case EM_FAILCODE.INVALID_USER:
                    failMsg = "INVALID_USER(无效人数据)";
                    break;
                case EM_FAILCODE.FAILED_GET_SUBSERVICE:
                    failMsg = "FAILED_GET_SUBSERVICE(能力集子服务获取失败)";
                    break;
                case EM_FAILCODE.FAILED_GET_METHOD:
                    failMsg = "FAILED_GET_METHOD(获取组件的方法集失败)";
                    break;
                case EM_FAILCODE.FAILED_GET_SUBCAPS:
                    failMsg = "FAILED_GET_SUBCAPS(获取资源实体能力集失败)";
                    break;
                case EM_FAILCODE.ERROR_INSERT_LIMIT:
                    failMsg = "ERROR_INSERT_LIMIT(已达插入上限)";
                    break;
                case EM_FAILCODE.ERROR_MAX_INSERT_RATE:
                    failMsg = "ERROR_MAX_INSERT_RATE(已达最大插入速度)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_FP:
                    failMsg = "FAILED_ERASE_FP(清除指纹数据失败)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_FACE:
                    failMsg = "FAILED_ERASE_FACE(清除人脸数据失败)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_CARD:
                    failMsg = "FAILED_ERASE_CARD(清除卡数据失败)";
                    break;
                case EM_FAILCODE.NO_RECORD:
                    failMsg = "NO_RECORD(没有记录)";
                    break;
                case EM_FAILCODE.NOMORE_RECORD:
                    failMsg = "NOMORE_RECORD(查找到最后，没有更多记录)";
                    break;
                case EM_FAILCODE.RECORD_ALREADY_EXISTS:
                    failMsg = "RECORD_ALREADY_EXISTS(下发卡或指纹时，数据重复)";
                    break;
                case EM_FAILCODE.MAX_FP_PERUSER:
                    failMsg = "MAX_FP_PERUSER(超过个人最大指纹记录数)";
                    break;
                case EM_FAILCODE.MAX_CARD_PERUSER:
                    failMsg = "MAX_CARD_PERUSER(超过个人最大卡片记录数)";
                    break;
                case EM_FAILCODE.EXCEED_MAX_PHOTOSIZE:
                    failMsg = "EXCEED_MAX_PHOTOSIZE(超出最大照片大小)";
                    break;
                case EM_FAILCODE.INVALID_USERID:
                    failMsg = "INVALID_USERID(用户ID无效(未找到客户))";
                    break;
                case EM_FAILCODE.EXTRACTFEATURE_FAIL:
                    failMsg = "EXTRACTFEATURE_FAIL(提取人脸特征失败)";
                    break;
                case EM_FAILCODE.PHOTO_EXIST:
                    failMsg = "PHOTO_EXIST(人脸照片已存在)";
                    break;
                case EM_FAILCODE.PHOTO_OVERFLOW:
                    failMsg = "PHOTO_OVERFLOW(超出最大人脸照片数)";
                    break;
                case EM_FAILCODE.INVALID_PHOTO_FORMAT:
                    failMsg = "INVALID_PHOTO_FORMAT(照片格式无效)";
                    break;
                case EM_FAILCODE.EXCEED_ADMINISTRATOR_LIMIT:
                    failMsg = "EXCEED_ADMINISTRATOR_LIMIT(超出管理员人数限制)";
                    break;
                default:
                    failMsg = "UNKNOWN(未知错误)";
                    break;
            }
            return failMsg;
        }

        

        /// <summary>
        /// 删除人员照片
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        public static (bool Success, string ErrorMessage) DeleteFace(IntPtr loginID, string userId)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonFace");


            string ErrorMessage = string.Empty;
            var data = Delete(loginID, userId);
            if (!data.Success)
            {
                var failcode = data.failcode;

                if (failcode.emCode == EM_FAILCODE.NOERROR)
                {
                    ErrorMessage = NETClient.GetLastError();
                    LogHelper.Error(ErrorMessage);
                }
                else
                {
                    ErrorMessage = GetFailCodeMsg(failcode.emCode);
                    LogHelper.Error(ErrorMessage);
                }
            }

            return (data.Success,"");
           
        }



        /// <summary>
        /// 删除人员照片
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        private static (NET_EM_FAILCODE failcode, bool Success) Delete(IntPtr loginID, string userId)
        {
            
            bool result = false;
            IntPtr pstInParam = IntPtr.Zero;
            IntPtr pstOutParam = IntPtr.Zero;
            var failcode = new NET_EM_FAILCODE();
            try
            {
                NET_IN_ACCESS_FACE_SERVICE_REMOVE stuFaceRemoveIn = new NET_IN_ACCESS_FACE_SERVICE_REMOVE();
                stuFaceRemoveIn.dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_ACCESS_FACE_SERVICE_REMOVE));
                stuFaceRemoveIn.nUserNum = 1;
                stuFaceRemoveIn.szUserID = new NET_IN_ACCESS_FACE_SERVICE_UserID[100];
                stuFaceRemoveIn.szUserID[0] = new NET_IN_ACCESS_FACE_SERVICE_UserID() { userID = userId };

                NET_OUT_ACCESS_FACE_SERVICE_REMOVE stuFaceRemoveOut = new NET_OUT_ACCESS_FACE_SERVICE_REMOVE();//{ sizeof(stuFaceROut) };
                stuFaceRemoveOut.dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_ACCESS_FACE_SERVICE_REMOVE));
                stuFaceRemoveOut.nMaxRetNum = 1;
                stuFaceRemoveOut.pFailCode = IntPtr.Zero;
                stuFaceRemoveOut.pFailCode = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_EM_FAILCODE)));


                NET_EM_FAILCODE stuFailCodeR = new NET_EM_FAILCODE();
                Marshal.StructureToPtr(stuFailCodeR, stuFaceRemoveOut.pFailCode, true);


                pstInParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_IN_ACCESS_FACE_SERVICE_REMOVE)));
                Marshal.StructureToPtr(stuFaceRemoveIn, pstInParam, true);



                pstOutParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_OUT_ACCESS_FACE_SERVICE_REMOVE)));
                Marshal.StructureToPtr(stuFaceRemoveOut, pstOutParam, true);

                result = NETClient.OperateAccessFaceService(loginID, EM_NET_ACCESS_CTL_FACE_SERVICE.REMOVE, pstInParam, pstOutParam, 5000);


                if (!result)
                {

                    var faceinfo = (NET_OUT_ACCESS_FACE_SERVICE_INSERT)Marshal.PtrToStructure(pstOutParam, typeof(NET_OUT_ACCESS_FACE_SERVICE_INSERT));

                    failcode = (NET_EM_FAILCODE)Marshal.PtrToStructure(faceinfo.pFailCode, typeof(NET_EM_FAILCODE));
                    
                }
                return (failcode, result);
            }
            catch (Exception)
            {

                return (failcode, result);
            }
            finally
            {

                if (pstInParam != IntPtr.Zero) Marshal.FreeHGlobal(pstInParam);
                if (pstOutParam != IntPtr.Zero) Marshal.FreeHGlobal(pstOutParam);
            }
        }





        //获取

        public static void GetFaceInfo1(IntPtr loginID, string szUserId)
        {

            SdkGuard.ThrowIfInvalid(loginID, "SetPersonFace");



            try
            {
                NET_IN_ACCESS_FACE_SERVICE_GET stuFaceGetIn = new NET_IN_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_ACCESS_FACE_SERVICE_GET)),
                    nUserNum = 1,
                    szUserID = new NET_IN_ACCESS_FACE_SERVICE_UserID[100]
                };
                stuFaceGetIn.szUserID[0] = new NET_IN_ACCESS_FACE_SERVICE_UserID() { userID = szUserId };//m_UserInfo.szUserID;

                NET_OUT_ACCESS_FACE_SERVICE_GET stuFaceGetOut = new()
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_ACCESS_FACE_SERVICE_GET)),
                    nMaxRetNum = 1,
                    pFaceInfo = IntPtr.Zero
                };
                stuFaceGetOut.pFaceInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_ACCESS_FACE_INFO)));
                stuFaceGetOut.pFailCode = IntPtr.Zero;
                stuFaceGetOut.pFailCode = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_EM_FAILCODE)));
                NET_ACCESS_FACE_INFO stuFaceInfo = new()
                {
                    nInFacePhotoLen = new int[5],
                    pFacePhoto = new IntPtr[5]
                };
                for (int i = 0; i < 5; i++)
                {
                    stuFaceInfo.nInFacePhotoLen[i] = 100 * 1024;
                    IntPtr tempPtr = IntPtr.Zero;
                    tempPtr = Marshal.AllocHGlobal(100 * 1024);
                    for (int j = 0; j < 100 * 1024; j++)
                    {
                        Marshal.WriteByte(tempPtr, j, 0);
                    }
                    stuFaceInfo.pFacePhoto[i] = tempPtr;
                }
                Marshal.StructureToPtr(stuFaceInfo, stuFaceGetOut.pFaceInfo, true);

                NET_EM_FAILCODE stuFailCode = new NET_EM_FAILCODE();
                Marshal.StructureToPtr(stuFailCode, stuFaceGetOut.pFailCode, true);

                IntPtr pstInParam = IntPtr.Zero;
                pstInParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_IN_ACCESS_FACE_SERVICE_GET)));
                Marshal.StructureToPtr(stuFaceGetIn, pstInParam, true);

                IntPtr pstOutParam = IntPtr.Zero;
                pstOutParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_OUT_ACCESS_FACE_SERVICE_GET)));
                Marshal.StructureToPtr(stuFaceGetOut, pstOutParam, true);
                //// 人脸数据,用户分配内存,返回个数同NET_IN_ACCESS_FACE_SERVICE_GET中的nUserNum,只返回人脸模版数据

                bool result = NETClient.OperateAccessFaceService(loginID, EM_NET_ACCESS_CTL_FACE_SERVICE.GET, pstInParam, pstOutParam, 5000);
                var get_face_service = (NET_OUT_ACCESS_FACE_SERVICE_GET)Marshal.PtrToStructure(pstOutParam, typeof(NET_OUT_ACCESS_FACE_SERVICE_GET));

                if (!result)
                {
                    stuFailCode = (NET_EM_FAILCODE)Marshal.PtrToStructure(get_face_service.pFailCode, typeof(NET_EM_FAILCODE));
                    if (stuFailCode.emCode == EM_FAILCODE.NOERROR)
                    {

                    }
                    else if (stuFailCode.emCode != EM_FAILCODE.UNKNOWN)
                    {

                    }
                }
                else
                {
                    stuFaceInfo = (NET_ACCESS_FACE_INFO)Marshal.PtrToStructure(get_face_service.pFaceInfo, typeof(NET_ACCESS_FACE_INFO));

                    if (stuFaceInfo.nFacePhoto > 0)
                    {

                    }
                }

            }
            catch (Exception)
            {

                //throw;
            }
        }


        public static bool GetIsExistenceFaceInfo(IntPtr loginID, string szUserId)
        {


            SdkGuard.ThrowIfInvalid(loginID, "SetPersonFace");
            NET_ACCESS_FACE_INFO? faceInfo = null;
            IntPtr pstInParam = IntPtr.Zero;
            IntPtr pstOutParam = IntPtr.Zero;
            IntPtr pFaceInfoBuffer = IntPtr.Zero;
            IntPtr pFailCodeBuffer = IntPtr.Zero;
            bool lb = false;

            try
            {
                // 1. 准备输入参数
                var stuFaceGetIn = new NET_IN_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf<NET_IN_ACCESS_FACE_SERVICE_GET>(),
                    nUserNum = 2,
                    szUserID = new NET_IN_ACCESS_FACE_SERVICE_UserID[100]  // 只分配需要的数量
                };
                stuFaceGetIn.szUserID[0] = new NET_IN_ACCESS_FACE_SERVICE_UserID { userID = szUserId };
                stuFaceGetIn.szUserID[1] = new NET_IN_ACCESS_FACE_SERVICE_UserID { userID = "01127262-188" };
                // 2. 准备输出参数
                const int maxPhotoSize = 100 * 1024;  // 可根据实际需求调整，或先查询所需大小
                var stuFaceGetOut = new NET_OUT_ACCESS_FACE_SERVICE_GET
                {
                    dwSize = (uint)Marshal.SizeOf<NET_OUT_ACCESS_FACE_SERVICE_GET>(),
                    nMaxRetNum = 1,
                    pFaceInfo = IntPtr.Zero,
                    pFailCode = IntPtr.Zero
                };

                // 分配 pFaceInfo 指向的结构体内存
                pFaceInfoBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<NET_ACCESS_FACE_INFO>());
                stuFaceGetOut.pFaceInfo = pFaceInfoBuffer;

                // 初始化 NET_ACCESS_FACE_INFO
                var stuFaceInfo = new NET_ACCESS_FACE_INFO
                {
                    nInFacePhotoLen = new int[5],
                    pFacePhoto = new IntPtr[5]
                };

                for (int i = 0; i < 5; i++)
                {
                    stuFaceInfo.nInFacePhotoLen[i] = maxPhotoSize;
                    stuFaceInfo.pFacePhoto[i] = Marshal.AllocHGlobal(maxPhotoSize);

                }
                Marshal.StructureToPtr(stuFaceInfo, pFaceInfoBuffer, false);

                // 分配 pFailCode 指向的内存
                pFailCodeBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<NET_EM_FAILCODE>());
                stuFaceGetOut.pFailCode = pFailCodeBuffer;
                Marshal.StructureToPtr(new NET_EM_FAILCODE(), pFailCodeBuffer, false);

                // 封送输入/输出参数到非托管内存
                pstInParam = Marshal.AllocHGlobal(Marshal.SizeOf<NET_IN_ACCESS_FACE_SERVICE_GET>());
                Marshal.StructureToPtr(stuFaceGetIn, pstInParam, false);

                pstOutParam = Marshal.AllocHGlobal(Marshal.SizeOf<NET_OUT_ACCESS_FACE_SERVICE_GET>());
                Marshal.StructureToPtr(stuFaceGetOut, pstOutParam, false);

                // 3. 调用 SDK 函数
                bool result = NETClient.OperateAccessFaceService(loginID, EM_NET_ACCESS_CTL_FACE_SERVICE.GET,
                                                                 pstInParam, pstOutParam, 5000);
                //NET_IN_ACCESS_FACE_SERVICE_GET

                // 4. 从输出参数中提取结果
                var output = Marshal.PtrToStructure<NET_OUT_ACCESS_FACE_SERVICE_GET>(pstOutParam);

                if (!result)
                {
                    // 获取失败代码
                    NET_EM_FAILCODE failCode = Marshal.PtrToStructure<NET_EM_FAILCODE>(output.pFailCode);

                    LogHelper.Error($"查询人员编号：{szUserId}，的图片信息失败。Error code: {failCode.emCode}");
                    return lb;
                }

                // 成功，获取人脸信息
                faceInfo = Marshal.PtrToStructure<NET_ACCESS_FACE_INFO>(output.pFaceInfo);
                if (faceInfo.HasValue)
                {
                    // 根据实际照片数量复制数据到托管数组（如果需要）
                    // 注意：faceInfo.pFacePhoto 中的 IntPtr 指向的数据需要根据实际长度读取
                    // 此处仅返回结构体（包含指针），调用者需知道如何释放

                    if (faceInfo.Value.nFacePhoto > 0)
                    {
                        lb = true;
                    }

                }

                return lb;
            }
            catch (Exception e)
            {
                LogHelper.Error($"查询人员编号：{szUserId}，的图片信息失败。", e);
                return lb;
            }

            finally
            {
                // 释放所有非托管内存（注意：若返回的 faceInfo 包含指向照片缓冲区的指针，则不应在此释放，需由调用者管理）
                if (pstInParam != IntPtr.Zero) Marshal.FreeHGlobal(pstInParam);
                if (pstOutParam != IntPtr.Zero) Marshal.FreeHGlobal(pstOutParam);
                if (pFailCodeBuffer != IntPtr.Zero) Marshal.FreeHGlobal(pFailCodeBuffer);

                if (pFaceInfoBuffer != IntPtr.Zero)
                {
                    // 在释放结构体之前，先释放内部照片缓冲区
                    var temp = Marshal.PtrToStructure<NET_ACCESS_FACE_INFO>(pFaceInfoBuffer);
                    for (int i = 0; i < 5 && temp.pFacePhoto[i] != IntPtr.Zero; i++)
                    {
                        Marshal.FreeHGlobal(temp.pFacePhoto[i]);
                    }
                    Marshal.FreeHGlobal(pFaceInfoBuffer);
                }
            }

        }


        /// <summary>
        /// 异步下载图片并压缩至 90KB 以内（JPEG 格式，动态调整质量）
        /// </summary>
        /// <param name="url">图片URL</param>
        /// <returns>压缩后的字节数组（若压缩失败则返回空数组）</returns>
        public static async Task<byte[]> DownloadAndCompressImageTo90KbAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return Array.Empty<byte>();

            try
            {
                using var client = new HttpClient(new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (_, _, _, _) => true
                });
                client.Timeout = TimeSpan.FromSeconds(10);

                // 1. 下载原始图片字节
                byte[] originalBytes = await client.GetByteArrayAsync(url);

                // 2. 从字节创建 Bitmap（需确保是有效图片）
                using var ms = new MemoryStream(originalBytes);
                using var originalBitmap = new Bitmap(ms);

                // 3. 动态压缩：从质量 90 开始，逐步降低直到大小 <= 90KB，或降到最低质量 10
                const int MAX_SIZE = 90 * 1024; // 90 KB
                int quality = 90;
                byte[] compressedBytes = null;

                while (quality >= 10)
                {
                    compressedBytes = CompressToJpeg(originalBitmap, quality);
                    if (compressedBytes.Length <= MAX_SIZE)
                        return compressedBytes; // 成功达到要求

                    quality -= 10; // 每次降低 10 个质量点，可调整步长
                }

                // 即使质量降到最低仍超过 90KB，返回当前最接近的结果（仍可能 >90KB）
                return compressedBytes ?? Array.Empty<byte>();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"图片压缩失败：{ex.Message}", ex);
                return Array.Empty<byte>();
            }
        }

        /// <summary>
        /// 将 Bitmap 按指定 JPEG 质量压缩并返回字节数组
        /// </summary>
        private static byte[] CompressToJpeg(Bitmap bitmap, int quality)
        {
            var encoderParameters = new EncoderParameters(1);
            encoderParameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);

            var jpegCodec = ImageCodecInfo.GetImageEncoders()
                .FirstOrDefault(codec => codec.MimeType == "image/jpeg");

            using var stream = new MemoryStream();
            if (jpegCodec != null)
                bitmap.Save(stream, jpegCodec, encoderParameters);
            else
                bitmap.Save(stream, ImageFormat.Jpeg); // 后备方案

            return stream.ToArray();
        }



        public static bool Clear(IntPtr loginID)
        {



            SdkGuard.ThrowIfInvalid(loginID, "SetPersonFace");
            IntPtr inFacePtr = IntPtr.Zero;
            IntPtr outFacePtr = IntPtr.Zero;
            try
            {
                //清空人脸
                NET_IN_CLEAR_FACE_INFO inClearFaceInfo = new NET_IN_CLEAR_FACE_INFO();
                inClearFaceInfo.dwSize = (uint)Marshal.SizeOf(typeof(NET_IN_CLEAR_FACE_INFO));
                NET_OUT_CLEAR_FACE_INFO outClearFaceInfo = new NET_OUT_CLEAR_FACE_INFO();
                outClearFaceInfo.dwSize = (uint)Marshal.SizeOf(typeof(NET_OUT_CLEAR_FACE_INFO));
                inFacePtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_IN_CLEAR_FACE_INFO)));
                Marshal.StructureToPtr(inClearFaceInfo, inFacePtr, true);
                outFacePtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_OUT_CLEAR_FACE_INFO)));
                Marshal.StructureToPtr(outClearFaceInfo, outFacePtr, true);
                bool ret = NETClient.FaceInfoOpreate(loginID, EM_FACEINFO_OPREATE_TYPE.CLEAR, inFacePtr, outFacePtr, 5000);
                return ret;
            }
            catch (Exception ex)
            {
                throw new Exception(ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(inFacePtr);
                Marshal.FreeHGlobal(outFacePtr);
            }

        }

    }
}
