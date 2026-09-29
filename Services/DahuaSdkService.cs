using DahuaMachineDocking.WebApi.Dtos;
using DaHuaMachineDocking.Distribute;
using DaHuaMachineDocking.Model;
using ISUPSDK.NETCore.Model;
using NetSDKCS;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 大华设备接入服务（单例）。
    /// 负责：SDK 初始化 → 监听设备主动注册 → 设备登录入池 → 实时事件监听 → 事件上传。
    /// </summary>
    public sealed class DahuaSdkService : IDisposable
    {
        private readonly ILogger<DahuaSdkService> _logger;
        private readonly Settings _settings;
        private readonly DeviceManager _devices;
        private readonly DeviceTaskQueue _tasks;
        private readonly IConfiguration _configuration;

        // SDK 回调委托必须持有字段引用，否则会被 GC 回收导致回调丢失
        private fDisConnectCallBack? _disConnectCallBack;
        private fServiceCallBack? _serviceCallBack;
        private fAnalyzerDataCallBack? _analyzerDataCallBack;

        // 在 DahuaSdkService 增加一个线程安全队列
        private readonly ConcurrentQueue<Device> _deviceOnlineQueue = new();

        // 后台消费任务
        private Task? _deviceConsumerTask;
        private CancellationTokenSource _cts = new();


        private IntPtr _reg = IntPtr.Zero;
        private int _started;

        public DahuaSdkService(
            ILogger<DahuaSdkService> logger,
            Settings settings,
            DeviceManager devices,
            DeviceTaskQueue tasks,
            IConfiguration configuration)
        {
            _logger = logger;
            _settings = settings;
            _devices = devices;
            _tasks = tasks;
            _configuration = configuration;
        }

        /// <summary>
        /// 启动 SDK 与主动注册监听服务
        /// </summary>
        public void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) == 1)
                return;

            try
            {
                _disConnectCallBack = new fDisConnectCallBack(OnDisConnect);
                _serviceCallBack = new fServiceCallBack(OnServiceOnline);
                _analyzerDataCallBack = new fAnalyzerDataCallBack(OnAnalyzerData);

                bool ok = NETClient.Init(_disConnectCallBack, IntPtr.Zero, null);
                LogHelper.Info("大华SDK初始化：" + ok);
                _logger.LogInformation("大华SDK初始化：{Ok}", ok);

                // 新增：启动后台消费线程，处理设备上线
                _deviceConsumerTask = Task.Run(ConsumeDeviceOnlineQueue, _cts.Token);


                StartListenServer();
            }
            catch (Exception ex)
            {
                LogHelper.Error("DahuaSdkService.Start 异常：", ex);
                _logger.LogError(ex, "启动大华 SDK 服务失败");
            }
        }
        private async Task ConsumeDeviceOnlineQueue()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                if (_deviceOnlineQueue.TryDequeue(out var dev))
                {
                    try
                    {
                        AddDevice(dev); // 放到普通托管线程执行，不再在SDK原生回调里执行
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"后台处理设备上线异常 SN:{dev.sn}", ex);
                    }
                }
                else
                {
                    await Task.Delay(100, _cts.Token);
                }
            }
        }
        /// <summary>
        /// 启动设备主动注册监听（Settings.InitPort）。
        ///
        /// 注意：CLIENT_ListenServer 由大华原生 dll 内部绑定 socket，无法传入 SO_REUSEADDR/SO_REUSEPORT，
        /// 所以它独占该端口 —— 同一台机器上不能再有第二个程序（例如旧的控制台版本）监听同一端口。
        /// 这里做三件事：配置范围校验 → 端口占用预检 → 失败带退避重试。
        /// </summary>
        private void StartListenServer()
        {
            string ip = _settings.ServerAddress?.Trim() ?? string.Empty;
            int port = _settings.InitPort;

            // 1) 配置校验：InitPort 是 int，(ushort) 强转会静默截断，必须先卡住范围
            if (string.IsNullOrWhiteSpace(ip))
            {
                LogHelper.Error("设备注册监听地址 ServerAddress 未配置，设备主动注册监听未启动");
                return;
            }

            if (port < 1 || port > 65535)
            {
                LogHelper.Error($"设备注册端口 InitPort 配置无效：{port}（应在 1-65535 之间），设备主动注册监听未启动");
                return;
            }

            // 2) 端口探测：仅作提示。大华 ListenServer 内部带 SO_REUSEADDR（实测两个实例可同时绑定同一端口），
            //    所以探测失败不代表监听会失败，这里只记提示，避免误报。
            if (!ProbePortAvailable(ip, port, out var probeMessage))
            {
                LogHelper.Info($"设备注册端口探测提示（不影响监听，SDK 支持端口复用）：{probeMessage}");
            }

            // 3) 监听失败带退避重试（旧进程刚退出、端口尚未释放时能自愈）
            int maxAttempts = Math.Max(1, _configuration.GetValue("DeviceRegister:MaxListenAttempts", 3));
            int delaySeconds = Math.Max(1, _configuration.GetValue("DeviceRegister:RetryDelaySeconds", 2));

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                LogHelper.Info($"启动大华服务监听：{ip}:{port}（第 {attempt}/{maxAttempts} 次）");
                _reg = NETClient.ListenServer(ip, (ushort)port, 1000, _serviceCallBack!, IntPtr.Zero);

                if (_reg != IntPtr.Zero)
                {
                    LogHelper.Info($"大华服务监听启动成功：{ip}:{port}");
                    return;
                }

                string error = NETClient.GetLastError();
                LogHelper.Error($"大华服务监听失败，错误码：{error}");
                _logger.LogError("设备主动注册监听失败（第 {Attempt}/{Max} 次）：{Error}", attempt, maxAttempts, error);

                if (attempt < maxAttempts)
                {
                    int waitSeconds = delaySeconds * attempt;
                    LogHelper.Info($"{waitSeconds} 秒后重试监听…");
                    Thread.Sleep(waitSeconds * 1000);
                }
            }

            LogHelper.Error($"大华服务监听连续 {maxAttempts} 次失败，设备将无法主动注册。" +
                            $"请确认 {ip}:{port} 未被占用（netstat -ano | findstr :{port}）、ServerAddress 是本机网卡 IP 而不是 127.0.0.1。");
        }

        /// <summary>
        /// 端口探测（TCP + UDP，均带 SO_REUSEADDR，绑定行为尽量贴近 SDK）。
        /// 仅用于提前给出诊断：大华 ListenServer 支持端口复用，探测不通过不代表监听会失败。
        /// </summary>
        private static bool ProbePortAvailable(string ip, int port, out string message)
        {
            var problems = new List<string>();

            IPAddress address;
            try
            {
                address = ip is "0.0.0.0" or "*"
                    ? IPAddress.Any
                    : IPAddress.Parse(ip);
            }
            catch (Exception ex)
            {
                message = $"监听地址 ServerAddress 无法解析：{ip}（{ex.Message}）";
                return false;
            }

            problems.AddRange(ProbeEndpoint(address, port, SocketType.Stream, ProtocolType.Tcp, "TCP"));
            problems.AddRange(ProbeEndpoint(address, port, SocketType.Dgram, ProtocolType.Udp, "UDP"));

            if (problems.Count > 0)
            {
                message = string.Join("；", problems);
                return false;
            }

            message = string.Empty;
            return true;
        }

        /// <summary>
        /// 试绑单个端点；带 SO_REUSEADDR，与 SDK 内部绑定行为一致，避免误报"端口被占用"。
        /// </summary>
        private static List<string> ProbeEndpoint(IPAddress address, int port, SocketType socketType, ProtocolType protocol, string name)
        {
            var problems = new List<string>();

            try
            {
                using var socket = new Socket(address.AddressFamily, socketType, protocol);
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                socket.Bind(new IPEndPoint(address, port));
            }
            catch (SocketException ex)
            {
                problems.Add(ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? $"{name} {port} 已被占用"
                    : $"{name} {port} 绑定失败：{ex.SocketErrorCode}");
            }
            catch (Exception ex)
            {
                problems.Add($"{name} {port} 探测异常：{ex.Message}");
            }

            return problems;
        }

        #region 设备主动注册（上线）回调

        /// <summary>
        /// 设备主动注册上线回调：SN + IP + Port → 登录并加入设备池，随后开启实时事件监听。
        /// </summary>
        private int OnServiceOnline(IntPtr lHandle, IntPtr pIp, ushort wPort, int lCommand, IntPtr pParam, uint dwParamLen, IntPtr dwUserData)
        {
            try
            {
                if (lCommand != 1) return 0;

                string strSn = Marshal.PtrToStringAnsi(pParam) ?? "";
                string ip = Marshal.PtrToStringAnsi(pIp) ?? "";

                if (string.IsNullOrWhiteSpace(strSn) || string.IsNullOrWhiteSpace(ip))
                {
                    LogHelper.Error("设备上线失败：SN或IP为空");
                    return -1;
                }

                LogHelper.Info($"设备主动注册上线：SN={strSn} IP={ip}:{wPort}");

                var device = new Device
                {
                    ip = ip,
                    port = wPort,
                    sn = strSn,
                    user = string.IsNullOrWhiteSpace(_settings.DeviceUserName) ? "admin" : _settings.DeviceUserName,
                    password = _settings.DevicePassword ?? ""
                };

                // ✅ 只入队，不执行AddDevice！快速退出SDK原生回调
                _deviceOnlineQueue.Enqueue(device);
                return 1;
            }
            catch (Exception ex)
            {
                LogHelper.Error("设备上线回调异常：", ex);
                return 0;
            }
        }

        #endregion

        #region 设备掉线回调

        private void OnDisConnect(IntPtr lLoginID, IntPtr pchDVRIP, int nDVRPort, IntPtr dwUser)
        {
            try
            {
                if (lLoginID == IntPtr.Zero)
                {
                    LogHelper.Info("断开回调：无效登录ID");
                    return;
                }

                string deviceIp = pchDVRIP == IntPtr.Zero ? "未知IP" : Marshal.PtrToStringAnsi(pchDVRIP) ?? "未知IP";

                // 用反向索引反查设备：回调只给 loginID，不必遍历设备池
                if (!_devices.TryGetByLoginId(lLoginID, out var offline))
                {
                    NETClient.Logout(lLoginID);
                    LogHelper.Info($"设备[{deviceIp}:{nDVRPort}]已断开，未找到设备信息，已注销");
                    return;
                }

                LogHelper.Info($"设备[{offline.MachineSN}]断开连接，开始清理");

                NETClient.Logout(lLoginID);

                // 清反向索引 + 移出设备池 + 取消后台任务令牌
                _devices.Unregister(offline.MachineSN);

                FailUnfinishedTasks(offline.MachineSN);

                LogHelper.Info($"设备[{offline.MachineSN}]清理完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error("设备掉线回调异常：", ex);
            }
        }

        #endregion

        #region 设备登录与设备池

        /// <summary>
        /// 登录设备并加入设备池，同时开启实时事件监听。
        /// </summary>
        public bool AddDevice(Device device)
        {
            try
            {
                if (_devices.Devices.ContainsKey(device.sn))
                {
                    LogHelper.Info($"设备{device.sn}已在线，无需重复添加");
                    return true;
                }

                IntPtr loginID = device.Login();
                if (loginID == IntPtr.Zero)
                {
                    LogHelper.Error($"设备{device.sn}登录失败，错误码：{NETClient.GetLastError()}");
                    return false;
                }

                var machine = new im_machine
                {
                    MachineSN = device.sn,
                    lLoginID = loginID,
                    Ip = device.ip,
                    Port = device.port.ToString(),
                    LinkTime = DateTime.Now,
                    adminId = string.IsNullOrWhiteSpace(_settings.DeviceAdminId) ? "999" : _settings.DeviceAdminId,
                    adminName = string.IsNullOrWhiteSpace(_settings.DeviceAdminName) ? "kr" : _settings.DeviceAdminName,
                    adminPwd = string.IsNullOrWhiteSpace(_settings.DeviceAdminPwd) ? "654321" : _settings.DeviceAdminPwd,
                    Device = device
                };

                // 登记设备池 + loginID → deviceSn 反向索引 + 后台任务令牌
                _devices.Register(machine);

                // 开启实时事件（刷脸/门禁）监听
                bool listenOk = Listen(loginID);
                LogHelper.Info($"设备{device.sn}添加成功，事件监听：{(listenOk ? "成功" : "失败")}");
                _logger.LogInformation("设备 {DeviceSn} 已上线，事件监听：{ListenOk}", device.sn, listenOk);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"添加设备异常：{device.sn}", ex);
                return false;
            }
        }

        /// <summary>
        /// 注销设备（主动下线）
        /// </summary>
        public bool RemoveDevice(string deviceSn)
        {
            if (string.IsNullOrWhiteSpace(deviceSn))
                return false;

            string sn = deviceSn.Trim();
            if (!_devices.Devices.TryGetValue(sn, out var machine) || machine == null)
                return false;

            if (machine.lLoginID != IntPtr.Zero)
                NETClient.Logout(machine.lLoginID);

            // 清反向索引 + 移出设备池 + 取消后台任务令牌
            _devices.Unregister(sn);

            FailUnfinishedTasks(sn);

            LogHelper.Info($"设备{sn}已主动注销");
            return true;
        }

        #endregion

        #region 实时事件监听

        /// <summary>
        /// 开启实时事件（智能/门禁）监听
        /// </summary>
        public bool Listen(IntPtr loginID)
        {
            try
            {
                IntPtr realHandle = NETClient.RealLoadPicture(
                    loginID,
                    0,
                    (uint)EM_EVENT_IVS_TYPE.ALL,
                    true,
                    _analyzerDataCallBack,
                    loginID,
                    IntPtr.Zero);

                if (realHandle == IntPtr.Zero)
                {
                    LogHelper.Error("RealLoadPicture失败：" + GetError.ErrorMessage());
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error("Listen异常：", ex);
                return false;
            }
        }

        /// <summary>
        /// 门禁/刷脸实时事件回调（核心）
        /// </summary>
        private int OnAnalyzerData(
            IntPtr lAnalyzerHandle,
            uint dwEventType,
            IntPtr pEventInfo,
            IntPtr pBuffer,
            uint dwBufSize,
            IntPtr dwUser,
            int nSequence,
            IntPtr reserved)
        {
            try
            {
                if ((EM_EVENT_IVS_TYPE)dwEventType != EM_EVENT_IVS_TYPE.ACCESS_CTL)
                    return 0;

                var info = Marshal.PtrToStructure<NET_DEV_EVENT_ACCESS_CTL_INFO>(pEventInfo);
                if (!info.bStatus) return 0;

                // 抓拍图
                byte[]? pic = null;
                if (pBuffer != IntPtr.Zero && dwBufSize > 0)
                {
                    pic = new byte[dwBufSize];
                    Marshal.Copy(pBuffer, pic, 0, (int)dwBufSize);
                }

                // 解析 SN：UserID 形如 "10{webId}-{machineSN}"
                string[] snArr = info.szUserID.Split('-', StringSplitOptions.RemoveEmptyEntries);
                if (snArr.Length < 2) return 0;

                info.szUserID = snArr[0];

                // 事件归属优先按登录句柄反查（dwUser 就是 RealLoadPicture 时传入的 loginID），
                // 比解析 UserID 后缀可靠；反查不到时回退到 UserID 后缀。
                string machineSn = _devices.TryGetByLoginId(dwUser, out var eventMachine)
                    ? eventMachine.MachineSN
                    : snArr[1];

                UploadSnapData(machineSn, info, pic);
                return 1;
            }
            catch (Exception ex)
            {
                LogHelper.Error("门禁事件回调异常：", ex);
                return 0;
            }
        }

        /// <summary>
        /// 上传抓拍数据并保存图片
        /// </summary>
        private void UploadSnapData(string machineSn, NET_DEV_EVENT_ACCESS_CTL_INFO info, byte[]? pic)
        {
            try
            {
                DateTime shuaTime = ResolveEventTime(info);

                // 卡号（设备上报为 16 进制）
                string cardNo = "";
                if (!string.IsNullOrWhiteSpace(info.szCardNo))
                {
                    try { cardNo = long.Parse(info.szCardNo, NumberStyles.HexNumber).ToString(); }
                    catch { cardNo = info.szCardNo; }
                }

                // 用户类型解析
                int userType = 0, userId = 0;
                if (!string.IsNullOrEmpty(info.szUserID))
                {
                    var uid = info.szUserID;
                    if (uid.StartsWith("10")) { userType = 1; int.TryParse(uid[2..], out userId); }
                    else if (uid.StartsWith("20")) { userType = 2; int.TryParse(uid[2..], out userId); }
                    else if (uid.StartsWith("30")) { userType = 3; int.TryParse(uid[2..], out userId); }
                }

                string eventId = $"{machineSn}_{userType}_{userId}_{shuaTime:yyyyMMddHHmmss}";
                string picPath = "";
                string picUrl = "";

                // 保存抓拍图
                if (pic != null && pic.Length > 0 && !string.IsNullOrWhiteSpace(_settings.PicturePath))
                {
                    string dateDir = shuaTime.ToString("yyyyMMdd");
                    string baseDir = Path.Combine(_settings.PicturePath, machineSn, dateDir);
                    Directory.CreateDirectory(baseDir);

                    picPath = Path.Combine(baseDir, $"{eventId}.jpg");
                    string relativePath = Common.RemoveDriveLetter(picPath);
                    picUrl = _settings.PictureUrl + relativePath.Replace('\\', '/');

                    Common.SaveImageFromBytes(pic, picPath);
                }

                var events = new Events
                {
                    eventId = eventId,
                    data = new ExtData
                    {
                        ExtEventCardNo = info.szCardNo,
                        ExtEventPersonNo = userId.ToString(),
                        ExtEventPicture = picPath,
                        ExtEventPictureURL = picUrl,
                        Time = shuaTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        UserType = userType
                    },
                    srcParentIndex = machineSn,
                    srcName = machineSn,
                    srcType = "大华人脸机",
                    eventType = string.IsNullOrEmpty(picPath) ? "198914" : "196893",
                    happenTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                };

                // 推送到平台（不阻塞 SDK 回调线程）
                _ = PushAccessEvnet.Send(events, _settings, 0)
                    .ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                            LogHelper.Error($"事件推送失败：{eventId}", t.Exception!);
                    }, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                LogHelper.Error("上传抓拍数据异常：", ex);
            }
        }

        /// <summary>
        /// 事件时间解析：设备上报 UTC，本地为 UTC+8。
        /// 使用 DateTime.AddHours 修正，避免原实现直接 dwHour+8 在跨天时越界。
        /// </summary>
        private static DateTime ResolveEventTime(NET_DEV_EVENT_ACCESS_CTL_INFO info)
        {
            try
            {
                return ToLocalTime(info.UTC);
            }
            catch
            {
                try
                {
                    return ToLocalTime(info.RealUTC);
                }
                catch
                {
                    return DateTime.Now;
                }
            }
        }

        private static DateTime ToLocalTime(NET_TIME_EX t)
            => new DateTime((int)t.dwYear, (int)t.dwMonth, (int)t.dwDay,
                   (int)t.dwHour, (int)t.dwMinute, (int)t.dwSecond,
                   (int)t.dwMillisecond, DateTimeKind.Utc)
               .AddHours(8);

        #endregion

        /// <summary>
        /// 设备离线后，把它尚未完成的下发任务直接标记为失败，不让它们跑到 SDK 调用才报错。
        /// </summary>
        private void FailUnfinishedTasks(string deviceSn)
        {
            _ = _tasks.FailUnfinishedByDeviceAsync(deviceSn, $"设备已掉线：{deviceSn}")
                .ContinueWith(t =>
                {
                    if (t.IsFaulted)
                        LogHelper.Error($"标记设备{deviceSn}未完成任务失败时异常：", t.Exception!);
                }, TaskScheduler.Default);
        }

        public void Dispose()
        {
            try
            {
                if (_reg != IntPtr.Zero)
                {
                    NETClient.StopListen(_reg);
                    _reg = IntPtr.Zero;
                }

                foreach (var machine in _devices.Devices.Values)
                {
                    if (machine.lLoginID != IntPtr.Zero)
                        NETClient.Logout(machine.lLoginID);
                }

                foreach (var cts in _devices.DeviceTasks.Values)
                {
                    cts.Cancel();
                    cts.Dispose();
                }

                // 清空设备池 + loginID 反向索引 + 后台任务令牌
                _devices.ClearAll();

                NETClient.Cleanup();
                LogHelper.Info("大华 SDK 资源清理完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error("释放 SDK 资源异常：", ex);
            }
        }
    }
}
