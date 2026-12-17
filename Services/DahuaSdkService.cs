using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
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
        private readonly AcsEventPublisher _publisher;
        private readonly DahuaLoggingOptions _logOptions;
        private readonly IConfiguration _configuration;
        private readonly SnapEventIngestService _snapIngest;

        // SDK 回调委托必须持有字段引用，否则会被 GC 回收导致回调丢失
        private fDisConnectCallBack? _disConnectCallBack;
        private fServiceCallBack? _serviceCallBack;
        private fAnalyzerDataCallBack? _analyzerDataCallBack;

        // 设备上线待处理表：按 SN 去重（设备反复上下线时不会堆积重复项）
        private readonly ConcurrentDictionary<string, Device> _deviceOnlinePending = new(StringComparer.OrdinalIgnoreCase);

        // 后台消费任务
        private Task? _deviceConsumerTask;
        private CancellationTokenSource _cts = new();


        private IntPtr _reg = IntPtr.Zero;
        private int _started;
        private int _sdkInitialized;

        public DahuaSdkService(
            ILogger<DahuaSdkService> logger,
            Settings settings,
            DeviceManager devices,
            DeviceTaskQueue tasks,
            AcsEventPublisher publisher,
            DahuaLoggingOptions logOptions,
            IConfiguration configuration,
            SnapEventIngestService snapIngest)
        {
            _logger = logger;
            _settings = settings;
            _devices = devices;
            _tasks = tasks;
            _publisher = publisher;
            _logOptions = logOptions;
            _configuration = configuration;
            _snapIngest = snapIngest;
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

                // SDK 原生日志（设备协议层排障的唯一入口），必须在 Init 之前开启
                StartSdkLog();

                bool ok = NETClient.Init(_disConnectCallBack, IntPtr.Zero, null);
                _logger.LogInformation("大华SDK初始化：{Ok}", ok);

                if (ok)
                {
                    Interlocked.Exchange(ref _sdkInitialized, 1);
                }

                // 新增：启动后台消费线程，处理设备上线
                _deviceConsumerTask = Task.Run(ConsumeDeviceOnlineQueue, _cts.Token);


                StartListenServer();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "启动大华 SDK 服务失败");
            }
        }
        private async Task ConsumeDeviceOnlineQueue()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                var processed = false;

                foreach (var key in _deviceOnlinePending.Keys)
                {
                    if (!_deviceOnlinePending.TryRemove(key, out var dev))
                    {
                        continue;
                    }

                    processed = true;

                    try
                    {
                        AddDevice(dev); // 放到普通托管线程执行，不再在SDK原生回调里执行
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"后台处理设备上线异常 SN:{dev.sn}", ex);
                    }
                }

                if (!processed)
                {
                    await Task.Delay(100, _cts.Token);
                }
            }
        }
        /// <summary>
        /// 开启大华 SDK 原生日志（<c>NETClient.LogOpen</c>）。
        /// 目录/大小/文件数由 <c>Dahua:Logging</c> 控制；失败只告警，不影响 SDK 启动。
        /// </summary>
        private void StartSdkLog()
        {
            if (!_logOptions.EnableSdkLog)
            {
                LogHelper.Info("大华 SDK 日志：未启用（Dahua:Logging:EnableSdkLog=false）");
                return;
            }

            try
            {
                var directory = Path.GetFullPath(
                    string.IsNullOrWhiteSpace(_logOptions.SdkLogDirectory) ? "./logs/sdk/" : _logOptions.SdkLogDirectory,
                    AppContext.BaseDirectory);

                Directory.CreateDirectory(directory);

                var info = new NET_LOG_SET_PRINT_INFO
                {
                    dwSize = (uint)Marshal.SizeOf<NET_LOG_SET_PRINT_INFO>(),
                    bSetFilePath = 1,
                    szLogFilePath = Path.Combine(directory, "sdk_log.log"),
                    bSetFileSize = 1,
                    nFileSize = _logOptions.SdkLogFileSize,
                    bSetFileNum = 1,
                    nFileNum = _logOptions.SdkLogFileCount,
                    bSetPrintStrategy = 1,
                    nPrintStrategy = 0, // 0 = 输出到文件
                };

                var ok = NETClient.LogOpen(info);

                if (ok)
                {
                    LogHelper.Info($"大华 SDK 日志：已开启（{info.szLogFilePath}）");
                }
                else
                {
                    LogHelper.Warn($"大华 SDK 日志：开启失败（{Path.Combine(directory, "sdk_log.log")}）");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("开启大华 SDK 日志异常：", ex);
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

                // ✅ 只入表，不执行AddDevice！快速退出SDK原生回调；同一 SN 重复上线会被覆盖
                _deviceOnlinePending[device.sn] = device;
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

        #region 运行状态（供 /api/devices 与 /health 使用）

        /// <summary>SDK 是否初始化成功。</summary>
        public bool IsSdkInitialized => Volatile.Read(ref _sdkInitialized) == 1;

        /// <summary>设备注册监听句柄（IntPtr.Zero = 未监听）。</summary>
        public IntPtr ListenHandle => _reg;

        /// <summary>监听地址（配置 ServerAddress）。</summary>
        public string ListenAddress => _settings.ServerAddress ?? string.Empty;

        /// <summary>监听端口（配置 InitPort）。</summary>
        public int ListenPort => _settings.InitPort;

        /// <summary>手动重启设备注册监听（排障用：端口被旧进程占用后无需重启服务）。</summary>
        public bool RestartListen()
        {
            if (_reg != IntPtr.Zero)
            {
                NETClient.StopListen(_reg);
                _reg = IntPtr.Zero;
            }

            StartListenServer();
            return _reg != IntPtr.Zero;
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
                    Ip = device.ip,
                    Port = device.port.ToString(),
                    LinkTime = DateTime.Now,
                    adminId = string.IsNullOrWhiteSpace(_settings.DeviceAdminId) ? "999" : _settings.DeviceAdminId,
                    adminName = string.IsNullOrWhiteSpace(_settings.DeviceAdminName) ? "kr" : _settings.DeviceAdminName,
                    adminPwd = string.IsNullOrWhiteSpace(_settings.DeviceAdminPwd) ? "654321" : _settings.DeviceAdminPwd,
                    Device = device
                };

                // 登记设备池 + loginID 映射 + 后台任务令牌
                _devices.Register(machine, loginID);

                // 开启实时事件（刷脸/门禁）监听
                bool listenOk = Listen(loginID);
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

            if (_devices.TryGetLoginId(sn, out var loginId))
                NETClient.Logout(loginId);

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
        /// 门禁/刷脸实时事件回调（核心）。
        ///
        /// <para>
        /// <b>刷卡失败（<c>bStatus=false</c>）也入库</b>：设备侧的成功/失败结果写进报文
        /// <c>data.ExtEventResult</c>，事件类型码按设备上报的开门方式判定（人脸 196893 / 刷卡 198914），
        /// 下游可据此区分成功与失败的刷卡。
        /// </para>
        /// <para>
        /// 回调只做"取原始事件 → 交给统一入口 <see cref="SnapEventIngestService"/>（Ingest）"：
        /// 不在这里组装报文、不在这里落图片、不写任何存储，异常只记警告。
        /// 落图 / 组装 / 投递事件管道（队列 → 消费者 → 入库 + 转发下游）由后台 worker 完成。
        /// </para>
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

                // 抓拍图
                byte[]? pic = null;
                if (pBuffer != IntPtr.Zero && dwBufSize > 0)
                {
                    pic = new byte[dwBufSize];
                    Marshal.Copy(pBuffer, pic, 0, (int)dwBufSize);
                }

                // 事件归属只按登录句柄反查（dwUser 就是 RealLoadPicture 时传入的 loginID）：
                // 不再解析 szUserID 里的 "-设备SN" 后缀（人员 ID 规则变化时那段不可靠）。
                if (!_devices.TryGetByLoginId(dwUser, out var eventMachine))
                {
                    LogHelper.Warn(
                        $"门禁事件无法归属设备，已跳过：loginID={dwUser}，UserID={info.szUserID ?? "(空)"}，bStatus={info.bStatus}");
                    return 0;
                }

                // 统一入口（对应参考实现 IsupAmsService.OnAlarmReceived → Ingest）：
                // 门禁/刷脸回调进来的事件，经 Dispatcher → FromEvents 会在信封上固定 Major=5（门禁事件），
                // 再由队列消费者 ToRecord() 落库；不在这里组装报文、不在这里落图片、不写任何存储，异常只记警告。
                // 投影前置：回调里完成 SDK 结构体 → 业务快照，事件管道只传业务模型
                var rawInfo = DahuaEventMapper.ToRawInfo(eventMachine.MachineSN, info);
                var shuaTime = DahuaEventMapper.ResolveEventTime(info);
                _snapIngest.Ingest(eventMachine.MachineSN, rawInfo, pic, shuaTime);
                return 1;
            }
            catch (Exception ex)
            {
                // 与参考实现一致：回调里只记警告，异常不向 SDK 冒泡
                LogHelper.Warn($"门禁事件回调异常：{ex.Message}");
                return 0;
            }
        }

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

                foreach (var sn in _devices.Devices.Keys)
                {
                    if (_devices.TryGetLoginId(sn, out var loginId))
                        NETClient.Logout(loginId);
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
