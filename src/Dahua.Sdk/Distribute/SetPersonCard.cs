using NetSDKCS;
using System.Runtime.InteropServices;
using DahuaMachineDocking.Sdk.DeviceOps;
namespace DahuaMachineDocking.Sdk.Distribute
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
            cardId = CardNoConverter.ToDeviceCardNo(cardId);
            var data = AddCard(loginID, cardId, szUserId);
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
                        ErrorMessage = DevicePolicy.DescribeFailCode(failcode.emCode);
                        LogHelper.Error(ErrorMessage);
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
                    //LogHelper.Error(ErrorMessage);
                }
                else
                {

                    ErrorMessage = DevicePolicy.DescribeFailCode(failcode.emCode);
                    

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
