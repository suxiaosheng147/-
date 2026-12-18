using NetSDKCS;
using System.Runtime.InteropServices;

namespace DahuaMachineDocking.Sdk.Distribute
{
    /// <summary>
    /// 门禁远程控制：开门 / 关门 / 门状态。
    ///
    /// <para>
    /// 用法参考大华官方 Demo（<c>AccessDemo2s/AccessForm.cs</c>）：
    /// <c>CLIENT_ControlDevice(ACCESS_OPEN, NET_CTRL_ACCESS_OPEN{ REMOTE })</c> /
    /// <c>CLIENT_ControlDevice(ACCESS_CLOSE, NET_CTRL_ACCESS_CLOSE)</c> /
    /// <c>CLIENT_QueryDevState(DOOR_STATE, NET_DOOR_STATUS_INFO)</c>。
    /// </para>
    /// <para>
    /// 注意：常开 / 常闭需要额外下发门禁状态配置（<c>NET_CFG_ACCESS_TIMESCHEDULE_INFO.emState</c>），
    /// 本封装暂不涉及，避免误改现场门禁运行模式。
    /// </para>
    /// </summary>
    public static class DoorControl
    {
        /// <summary>远程开门（开门方式标记为远程）。</summary>
        public static (bool Ok, string? Error) Open(IntPtr loginID, int doorNo)
        {
            SdkGuard.ThrowIfInvalid(loginID, "DoorControl.Open");

            var info = new NET_CTRL_ACCESS_OPEN
            {
                dwSize = (uint)Marshal.SizeOf<NET_CTRL_ACCESS_OPEN>(),
                nChannelID = doorNo,
                szTargetID = IntPtr.Zero,
                szUserID = string.Empty,
                emOpenDoorType = EM_OPEN_DOOR_TYPE.REMOTE,
            };

            IntPtr ptr = IntPtr.Zero;

            try
            {
                ptr = Marshal.AllocHGlobal(Marshal.SizeOf<NET_CTRL_ACCESS_OPEN>());
                Marshal.StructureToPtr(info, ptr, false);

                return NETClient.ControlDevice(loginID, EM_CtrlType.ACCESS_OPEN, ptr, 5000)
                    ? (true, null)
                    : (false, NETClient.GetLastError());
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
        }

        /// <summary>远程关门。</summary>
        public static (bool Ok, string? Error) Close(IntPtr loginID, int doorNo)
        {
            SdkGuard.ThrowIfInvalid(loginID, "DoorControl.Close");

            var info = new NET_CTRL_ACCESS_CLOSE
            {
                dwSize = (uint)Marshal.SizeOf<NET_CTRL_ACCESS_CLOSE>(),
                nChannelID = doorNo,
            };

            IntPtr ptr = IntPtr.Zero;

            try
            {
                ptr = Marshal.AllocHGlobal(Marshal.SizeOf<NET_CTRL_ACCESS_CLOSE>());
                Marshal.StructureToPtr(info, ptr, false);

                return NETClient.ControlDevice(loginID, EM_CtrlType.ACCESS_CLOSE, ptr, 5000)
                    ? (true, null)
                    : (false, NETClient.GetLastError());
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
        }

        /// <summary>查询门状态（开 / 关 / 异常打开）。</summary>
        public static (bool Ok, string? Status, string? Error) GetStatus(IntPtr loginID, int doorNo)
        {
            SdkGuard.ThrowIfInvalid(loginID, "DoorControl.GetStatus");

            object raw = new NET_DOOR_STATUS_INFO();

            if (!NETClient.QueryDevState(
                    loginID,
                    EM_DEVICE_STATE.DOOR_STATE,
                    ref raw,
                    typeof(NET_DOOR_STATUS_INFO),
                    5000))
            {
                return (false, null, NETClient.GetLastError());
            }

            var info = (NET_DOOR_STATUS_INFO)raw;

            return (true, info.emStateType.ToString(), null);
        }
    }
}
