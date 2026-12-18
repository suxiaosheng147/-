using DahuaMachineDocking.WebApi.DeviceOps;
using System.Collections.Concurrent;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 在线设备池（线程安全）。
    ///
    /// 维护两张索引：
    /// - 正向：设备标识（MachineSN） → 设备运行时信息
    /// - 反向：登录句柄（lLoginID） → 设备标识 —— SDK 回调（掉线、实时事件）只给句柄，
    ///   靠它 O(1) 反查设备，不必遍历设备池。
    ///
    /// 约定：<b>任何真正调用设备 SDK 的入口，都必须先过 <see cref="EnsureOnline"/> 校验</b>——
    /// 尤其是从消息队列异步执行的任务，入队时在线不代表执行时仍然在线。
    /// </summary>
    public sealed class DeviceManager
    {
        /// <summary>
        /// 设备标识（MachineSN） → 设备运行时信息
        /// </summary>
        public ConcurrentDictionary<string, DeviceConnection> Devices { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 设备标识（MachineSN） → 该设备后台任务的取消令牌
        /// </summary>
        public ConcurrentDictionary<string, CancellationTokenSource> DeviceTasks { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 登录句柄（lLoginID） → 设备标识（MachineSN）
        /// </summary>
        private readonly ConcurrentDictionary<IntPtr, string> _loginIndex = new();

        /// <summary>
        /// 设备标识（MachineSN） → 登录句柄（lLoginID）
        /// 句柄唯一真源，业务层不再接触 SDK 句柄，门面经 provider 实时读取
        /// </summary>
        private readonly ConcurrentDictionary<string, IntPtr> _loginIds = new(StringComparer.OrdinalIgnoreCase);

        #region 登记 / 注销

        /// <summary>
        /// 设备上线登记：写入设备池，并建立 loginID → deviceSn 的反向索引。
        /// </summary>
        public void Register(DeviceConnection machine, IntPtr loginId)
        {
            if (machine == null || string.IsNullOrWhiteSpace(machine.MachineSN))
                return;

            string sn = machine.MachineSN.Trim();

            Devices[sn] = machine;
            DeviceTasks.TryAdd(sn, new CancellationTokenSource());

            if (loginId != IntPtr.Zero)
            {
                _loginIds[sn] = loginId;
                _loginIndex[loginId] = sn;
            }
        }

        /// <summary>
        /// 设备下线登记：清掉句柄、反向索引与后台任务令牌，最后移出设备池。
        /// 返回被移除的设备；设备不在池中时返回 null。
        /// </summary>
        public DeviceConnection? Unregister(string? deviceSn)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
                return null;

            string sn = deviceSn.Trim();
            if (!Devices.TryRemove(sn, out var machine) || machine == null)
                return null;

            if (_loginIds.TryRemove(sn, out var loginId) && loginId != IntPtr.Zero)
            {
                _loginIndex.TryRemove(loginId, out _);
            }

            if (DeviceTasks.TryRemove(sn, out var cts))
            {
                try
                {
                    cts.Cancel();
                    cts.Dispose();
                }
                catch
                {
                    // 令牌已释放等情况，忽略
                }
            }

            return machine;
        }

        /// <summary>
        /// 取设备级取消令牌（设备下线时会被取消），供进行中的 SDK 调用快速退出。
        /// 令牌源可能已被释放，取不到时返回 <see cref="CancellationToken.None"/>。
        /// </summary>
        public CancellationToken GetDeviceToken(string? deviceSn)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
            {
                return CancellationToken.None;
            }

            if (!DeviceTasks.TryGetValue(deviceSn.Trim(), out var cts))
            {
                return CancellationToken.None;
            }

            try
            {
                return cts.Token;
            }
            catch (ObjectDisposedException)
            {
                return CancellationToken.None;
            }
        }

        /// <summary>
        /// 清空全部登记（程序退出时使用）。
        /// </summary>
        public void ClearAll()
        {
            _loginIndex.Clear();
            _loginIds.Clear();
            Devices.Clear();
            DeviceTasks.Clear();
        }

        #endregion

        #region 查询

        /// <summary>
        /// 按设备标识取登录句柄（设备不在线或句柄无效时返回 false）
        /// </summary>
        public bool TryGetLoginId(string? deviceSn, out IntPtr loginId)
        {
            loginId = IntPtr.Zero;
            if (string.IsNullOrWhiteSpace(deviceSn))
                return false;

            return _loginIds.TryGetValue(deviceSn.Trim(), out loginId) && loginId != IntPtr.Zero;
        }

        /// <summary>
        /// 按设备标识取在线设备
        /// </summary>
        public bool TryGet(string? deviceSn, out DeviceConnection machine)
        {
            machine = null!;
            if (string.IsNullOrWhiteSpace(deviceSn))
                return false;

            string sn = deviceSn.Trim();
            if (Devices.TryGetValue(sn, out var found) && found != null && TryGetLoginId(sn, out _))
            {
                machine = found;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 按登录句柄反查设备（SDK 回调只有 lLoginID 时使用）。
        /// </summary>
        public bool TryGetByLoginId(IntPtr loginID, out DeviceConnection machine)
        {
            machine = null!;
            if (loginID == IntPtr.Zero)
                return false;

            if (_loginIndex.TryGetValue(loginID, out var sn) &&
                Devices.TryGetValue(sn, out var found) && found != null)
            {
                machine = found;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 设备是否在线
        /// </summary>
        public bool IsOnline(string? deviceSn)
            => TryGet(deviceSn, out _);

        /// <summary>
        /// SDK 调用前的在线守卫：设备必须已注册，且登录句柄有效。
        /// 校验失败时通过 <paramref name="reason"/> 给出可直接回传给调用方的原因。
        /// </summary>
        public bool EnsureOnline(string? deviceSn, out DeviceConnection machine, out string reason)
        {
            machine = null!;
            reason = string.Empty;

            if (string.IsNullOrWhiteSpace(deviceSn))
            {
                reason = "设备标识 DeviceSn 为空";
                return false;
            }

            string sn = deviceSn.Trim();

            if (!Devices.TryGetValue(sn, out var found) || found == null)
            {
                reason = $"设备未注册或已下线：{sn}";
                return false;
            }

            if (!TryGetLoginId(sn, out _))
            {
                reason = $"设备登录句柄已失效（可能刚掉线）：{sn}";
                return false;
            }

            machine = found;
            return true;
        }

        /// <summary>
        /// 当前在线设备快照
        /// </summary>
        public IReadOnlyCollection<DeviceConnection> Snapshot() => Devices.Values.ToList();

        /// <summary>
        /// 当前在线设备标识列表
        /// </summary>
        public IReadOnlyCollection<string> OnlineDeviceSns() => Devices.Keys.ToList();

        /// <summary>
        /// 当前在线设备数
        /// </summary>
        public int OnlineCount => Devices.Count;

        #endregion
    }
}
