using NetSDKCS;
using System.Runtime.InteropServices;
namespace DaHuaMachineDocking.Distribute
{
    internal class SetPersonCard
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="cardId"></param>
        /// <param name="szUserId"></param>
        /// <returns></returns>
        public static (bool lb, string erroStr) Add(IntPtr loginID, string cardId, string szUserId)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonCard");
            string ErrorMessage = "";
            var c = long.Parse(cardId);
            // 转为8位大写十六进制，不足左侧补0
            string hex8 = c.ToString("X8");
            // 每2个字符一组，反转组顺序
            var groups = new List<string>();
            for (int i = 0; i < hex8.Length; i += 2)
            {
                groups.Add(hex8.Substring(i, 2));
            }
            groups.Reverse();
            cardId  = string.Concat(groups);
            var data = AddCard(loginID, cardId, szUserId);
            if (!data.Success)
            {
                var failcode = data.failcode;

                if (failcode.emCode == EM_FAILCODE.NOERROR)
                {
                    ErrorMessage = NETClient.GetLastError();
                    Console.WriteLine(ErrorMessage);
                }
                else
                {
                    switch (failcode.emCode)
                    {

                        case EM_FAILCODE.RECORD_ALREADY_EXISTS:

                            var delData = DeleteCard(loginID, cardId);

                            if (delData.Success)
                            {
                                data = AddCard(loginID, cardId, szUserId);
                            }
                            break;
                        default:
                            break;
                    }
                    if (!data.Success)
                    {
                        ErrorMessage = GetFailCodeMsg(failcode.emCode);
                        Console.WriteLine(ErrorMessage);
                    }

                }
            }
            return (data.Success, ErrorMessage);
        }




        /// <summary>
        /// 添加卡
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="cardId"></param>
        /// <param name="szUserId"></param>
        /// <returns></returns>
        private static (NET_EM_FAILCODE failcode, bool Success) AddCard(IntPtr loginID, string cardId, string szUserId)
        {
           
            bool result = false;
            NET_ACCESS_CARD_INFO m_CardInfo = new()
            {
                szCardNo = cardId,
                szUserID = szUserId,
                emType = EM_ACCESSCTLCARD_TYPE.GENERAL,
            };
            NET_ACCESS_CARD_INFO[] stuInArray = [m_CardInfo];
            NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];
            NET_EM_FAILCODE failcode = new();
            try
            {
                result = NETClient.InsertOperateAccessCardService(loginID, stuInArray, out stuOutErrArray, 5000);
                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failcode = stuOutErrArray[i];

                    }
                }
                return (failcode, result);
            }
            catch (Exception)
            {

                return (failcode, result);
            }
        }

        /// <summary>
        /// 删除
        /// </summary>
        /// <param name="loginID">操作句柄</param>
        /// <param name="cardId">卡号</param>
        /// <returns></returns>
        public static (bool lb, string erroStr) Del(IntPtr loginID, string cardId)
        {
            SdkGuard.ThrowIfInvalid(loginID, "SetPersonCard");
            string ErrorMessage = "";
            var data = DeleteCard(loginID, cardId);

            if (!data.Success)
            {
                var failcode = data.failcode;

                if (failcode.emCode == EM_FAILCODE.NOERROR)
                {
                    ErrorMessage = NETClient.GetLastError();
                    //Console.WriteLine(ErrorMessage);
                }
                else
                {

                    ErrorMessage = GetFailCodeMsg(failcode.emCode);
                    

                }
            }
            return (data.Success, ErrorMessage);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="loginID"></param>
        /// <param name="cardId"></param>
        /// <returns></returns>
        private static (NET_EM_FAILCODE failcode, bool Success) DeleteCard(IntPtr loginID, string cardId)
        {
           
            bool result = false;
            NET_EM_FAILCODE failcode = new();
            try
            {
                NET_EM_FAILCODE[] stuOutErrArray = new NET_EM_FAILCODE[1];

                string[] CardId = [cardId];

                result = NETClient.RemoveOperateAccessCardService(loginID, CardId, out stuOutErrArray, 3000);


                if (!result)
                {
                    for (int i = 0; i < stuOutErrArray.Length; i++)
                    {
                        failcode = stuOutErrArray[i];
                    }
                }

                //判断卡号不存在直接返回正确
                switch (failcode.emCode)
                {
                    case EM_FAILCODE.CARD_NOT_EXIST
                        :

                        result = true;
                        break;
                }



                return (failcode, result);
            }
            catch (Exception)
            {

                return (failcode, result);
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


        public static bool Clear(IntPtr loginID)
        {


            SdkGuard.ThrowIfInvalid(loginID, "SetPersonCard");
            //clear card 清空卡
            NET_CTRL_RECORDSET_PARAM inParam = new NET_CTRL_RECORDSET_PARAM();
            inParam.dwSize = (uint)Marshal.SizeOf(typeof(NET_CTRL_RECORDSET_PARAM));
            inParam.emType = EM_NET_RECORD_TYPE.ACCESSCTLCARD;
            IntPtr inPtr = IntPtr.Zero;
            inPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_CTRL_RECORDSET_PARAM)));
            Marshal.StructureToPtr(inParam, inPtr, true);
            bool ret = NETClient.ControlDevice(loginID, EM_CtrlType.RECORDSET_CLEAR, inPtr, 10000);
            Marshal.FreeHGlobal(inPtr);
            return ret;
        }
    }
}
