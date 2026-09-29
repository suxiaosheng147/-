using NetSDKCS;
using System.Runtime.InteropServices;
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
        IntPtr pParam = Marshal.StringToHGlobalAnsi(sn);
        loginID = NETClient.LoginWithHighLevelSecurity(ip, port, user, password, EM_LOGIN_SPAC_CAP_TYPE.SERVER_CONN, pParam, ref _DeviceInfo);
        if (loginID != IntPtr.Zero)
        {
            return loginID;
        }
        string err1 = NETClient.GetLastError();

        return IntPtr.Zero;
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
