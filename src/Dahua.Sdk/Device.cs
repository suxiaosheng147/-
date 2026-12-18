using NetSDKCS;
using System.Runtime.InteropServices;

namespace DahuaMachineDocking.Sdk
{
public class Device
{
    public string ip = "";
    public string sn = "";
    public ushort port = 37777;
    public string user = "";
    public string password = "";
    public IntPtr loginID = IntPtr.Zero;

    private NET_DEVICEINFO_Ex _DeviceInfo = new ();


    public IntPtr Login()
    {
        if (loginID != IntPtr.Zero)
            return loginID;

        // 注意：pParam 是自己分配的非托管内存，必须释放（改造前未释放，每次登录泄漏一块）
        IntPtr pParam = Marshal.StringToHGlobalAnsi(sn);

        try
        {
            loginID = NETClient.LoginWithHighLevelSecurity(ip, port, user, password, EM_LOGIN_SPAC_CAP_TYPE.SERVER_CONN, pParam, ref _DeviceInfo);

            if (loginID != IntPtr.Zero)
            {
                return loginID;
            }

            // 改造前这里取了错误串却直接丢弃，登录失败无从排查
            string error = NETClient.GetLastError();
            LogHelper.Error($"设备登录失败 {ip}:{port}（SN={sn}）：{error}");

            return IntPtr.Zero;
        }
        finally
        {
            Marshal.FreeHGlobal(pParam);
        }
    }

    public bool Logout()
    {
        bool ret = false;
        if (loginID != IntPtr.Zero)
        {
            ret = NETClient.Logout(loginID);
        }
        return ret;
    }

    public override string ToString()
    {
        return string.Format("[{1}:{2}] {0}", sn, ip, port);
    }
}
}
