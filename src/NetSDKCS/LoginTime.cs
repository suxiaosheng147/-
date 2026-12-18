using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace NetSDKCS
{
    public class LoginTime
    {
        public static void SetLoginTime()
        {
            IntPtr pNetParam = IntPtr.Zero;
            // Timeout of login 登录时尝试建立连接的超时时间
            // Tiemout of sub-connect 设置子连接的超时时间
            NET_PARAM netParam = new NET_PARAM();
            netParam.nWaittime = 300000;
            netParam.nConnectTime = 5000;              
            netParam.nGetConnInfoTime = 3000;         
            pNetParam = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NET_PARAM)));
            Marshal.StructureToPtr(netParam, pNetParam, true);
            OriginalSDK.CLIENT_SetNetworkParam(pNetParam);
        }
    }
}
