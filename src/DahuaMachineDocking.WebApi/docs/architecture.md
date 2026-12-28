# 架构设计

> 本文描述**当前最新代码状态**的分层架构、依赖方向、启动流程与关键设计决策。
> 从旧单项目演进到本形态的动机与兼容口径见 [重构与迁移说明](refactor-notes.md)。

## 1. 总览

本服务是大华门禁/考勤设备的对接中间件：使用大华原生 SDK 长连接监听设备主动注册，维持设备会话与实时事件订阅；对上提供统一 HTTP API 并适配第三方平台（当前 KrSetting）的数据同步；对内用事件库 + 任务队列保证事件不丢、任务可追溯。

架构上分为四个物理项目，依赖方向严格单向：

```
[WebApi]  Controllers / Jobs / Services
   |
   +--> [Platform]  Contracts / KrSetting
   |         |
   |         +--> [Sdk]  DeviceOps / Distribute
   |                  |
   |                  +--> [NetSDKCS]
   |
   +--> [NetSDKCS]  for native dll copy only
```

各层全称：`WebApi` = DahuaMachineDocking.WebApi（宿主）、`Platform` = Dahua.Platform（平台业务）、`Sdk` = Dahua.Sdk（设备底座）、`NetSDKCS` = 大华 SDK P/Invoke 原生封装。

依赖方向为单向：`宿主 → Platform → Sdk → NetSDKCS`，宿主另直连 `NetSDKCS` 仅用于原生 dll 复制。各层要点见下表。

| 项目 | 程序集 | 目标框架 | 依赖 | 职责边界 |
|---|---|---|---|---|
| `NetSDKCS` | `NetSDKCS` | net8.0 | — | 大华 SDK 的 P/Invoke 原生结构体与方法封装 |
| `Dahua.Sdk` | `Dahua.Sdk` | net8.0 | `NetSDKCS` | 设备接入与设备交互；**不认识平台、事件管线、任务队列、下游转发** |
| `Dahua.Platform` | `Dahua.Platform` | net8.0 | `Dahua.Sdk` | 平台协议适配与同步编排；**不认识宿主 Controller / 中间件 / HTTP 状态映射** |
| `DahuaMachineDocking.WebApi` | `DahuaMachineDocking.WebApi` | net8.0 | 前三者 | HTTP 宿主、定时任务、事件管线、存储；业务规则不留在 Controller/Job（只做编排与 HTTP 映射） |

> ⚠️ **命名空间 caveat**：四个项目的 `RootNamespace` 都设为 `DahuaMachineDocking.WebApi`，因此代码里命名空间看起来"都在一处"。判断层次必须**按程序集/项目**，不能按命名空间。例如 `AccessControlErrorCodes.cs`、`DahuaEventMapper.cs` 物理上在 `Dahua.Sdk`，但命名空间沿用 `DahuaMachineDocking.WebApi.Services.EventPipeline`。

## 2. 关键设计决策：依赖倒置

底座与平台内核不依赖宿主，而是通过**端口（接口）倒置**由宿主实现被内核调用：

| 端口 | 定义方 | 实现方 | 作用 |
|---|---|---|---|
| `IDeviceEventSink` | 底座 `Dahua.Sdk/DeviceOps/IDeviceEventSink.cs` | 宿主 `Services/DeviceEventBridge.cs` | 底座把 SDK 门禁事件投影成 `SnapEventRawInfo` 交给宿主，不认识事件管线/队列/转发 |
| `IDeviceStatusListener` | 底座（同上文件） | 宿主 `DeviceEventBridge` | 设备掉线通知 → 宿主把未完成设备任务置失败 |
| `IPlatformTaskEnqueuer` | 平台 `Contracts/IPlatformTaskEnqueuer.cs` | 宿主 `Services/PlatformTaskEnqueuer.cs` | 平台同步命令落宿主任务库，平台内核不认识 `DeviceTaskQueue` |

此外 `IPlatformSyncQueue` 由具体平台实现（当前为 `KrSetting/KrPlatformSyncQueue`），是队列模式入队抽象（`Enabled`、`NewBatchId()`、`TryEnqueuePersonAsync/DoorAsync/LeaveAsync`）。

## 3. 各层职责

### 3.1 SDK 底座 `Dahua.Sdk`

- `DahuaSdkService`（单例）：SDK 初始化 → 监听设备主动注册（`NETClient` + `ListenServer`）→ 设备登录入池 → 开启实时事件监听（`RealLoadPicture`）→ 事件上传。
  - 上线回调 `OnServiceOnline` **只把设备放入待处理去重表后立即返回**，不在原生回调里登录；后台线程 `ConsumeDeviceOnlineQueue` 再调 `AddDevice`（避免在原生线程做重操作）。
  - 掉线回调 `OnDisConnect`：句柄反查、Logout、Unregister、通知宿主失败未完成任务。
  - 实时事件回调 `OnAnalyzerData` **只做**：SDK 结构体 → `DahuaEventMapper.ToRawInfo` 投影 → `IDeviceEventSink.OnAccessEvent`；**不落图、不组包、不写存储**。刷卡失败（`bStatus=false`）也上报，由宿主决定是否转发。
- `DeviceManager`：线程安全在线设备池，维护 `MachineSN→DeviceConnection`、`MachineSN→CancellationTokenSource`、`lLoginID→MachineSN` 三张索引；约定"任何真正调用 SDK 的入口都必须先过 `EnsureOnline`"。
- `DeviceOps/IDeviceOperations` + `DeviceOperations`：设备业务门面（人员/卡/人脸/门禁/初始化/校时/查询/探活/带明细写操作）；上层只依赖该接口，不再直接拼 `loginID` 调 SDK。每次调用经 `DeviceSession` 做**按设备串行、超时、错误分类、连续失败降级快速失败**。
- `DeviceConnection`：底座与业务层之间唯一的"在线设备"载体（SN / IP / 端口 / 上线时间 / admin 三件套），平台业务字段 `im_machine` 明确不属于该模型。
- `DahuaEventMapper`：SDK 边界投影，`NET_DEV_EVENT_ACCESS_CTL_INFO` → `SnapEventRawInfo`；事件时间按 UTC → RealUTC → Now 三级回退。
- 其他支撑：`Distribute/`（SDK 拼装与调用封装）、`Method/`（HttpHelper/JsonHepler/Common/Security/CronJobScheduler）、`DeviceOpsOptions`、`DeviceResult`、`SdkErrorCatalog`、`DeviceCapabilities`、`DeviceClock`、`AccessControlErrorCodes` / `AccessControlOpenMethods`（设备协议码表）。

### 3.2 平台业务 `Dahua.Platform`

把第三方平台 HTTP 协议适配成统一契约，驱动"拉取变更 → 调设备门面执行 → 回执平台"。

**对外契约（`Contracts/`）**

- `IPlatformIntegration`：平台适配器统一契约（`ProviderId`、概览、流式拉取人员/门禁/请假/事件、直发回执 `ReportXxxAsync`、队列整批回执 `SendReceiptAsync`、远程服务配置上报）。类注释明确：核心编排只依赖本契约与 `IDeviceOperations`，不感知具体平台的 URL、鉴权、报文模型与同步模式。
- `IPlatformPolicy`：平台策略（设备用户 ID 前缀、人员批次节奏）；通用编排与命令执行器只依赖该接口。
- `IPlatformSyncQueue` / `IPlatformTaskEnqueuer`：见第 2 节。
- `IPlatformQueueMode` / `IPlatformDeviceSyncJob` / `IPlatformStorageInitializer` / `IPlatformReceiptAdmin`：宿主与平台模块之间的通用开关、手动同步、建表与回执运维入口。
- `PlatformCronKeys`：平台定时任务 Cron 键统一口径 `Platform:{Provider}:Crontab:{Key}`。
- `PlatformSyncOrchestrator`：同步编排主线。
- `PlatformCommandApplier`：把平台命令组合成底座通用能力调用（直发与队列两条路径**共用**，保证行为一致）。
- `PlatformModels.cs`：平台无关交互模型（`PersonSyncCommand` / `DoorSyncCommand` / `LeaveSyncCommand` / `PersonBatch` / 回执上下文等）。

**通用平台定时任务（`Jobs/`，平台无关）**

- `PlatformDeviceSyncJob`：按 `Platform:{Provider}:Crontab:SyncDevices` 遍历在线设备调 `PlatformSyncOrchestrator`，并提供手动同步入口（`IPlatformDeviceSyncJob`）。
- `RemoteServiceConfigCronJob` / `RemoteServiceConfigPushService`：按 `Platform:{Provider}:Crontab:RemoteServiceConfig` 逐台上报设备绑定。

**KrSetting 适配器（`KrSetting/`）**

- `KrSettingPlatformIntegration`（约 1400 行）：承担平台概览、拉取、直发回执、队列整批回执、远程服务配置上报的全部协议细节。
- `KrSettingPlatformModule`：KR 专属注册入口（选项、API 客户端、`IPlatformPolicy`、回执库、`IPlatformSyncQueue`、回执任务）。
- `KrPlatformApiClient`：平台 HTTP 客户端；调用不向下透传取消令牌（恢复原行为，避免"已拉数据未回执丢失"）。
- `KrPlatformDtos/`：平台 wire DTO（保留 `[JsonProperty]` 与 Newtonsoft 序列化口径）；旧任务兼容 `OperationMachineResult` 保留 JSON 形状。
- `KrSettingOptions`：`Platform:KrSetting` 配置绑定（平台接口地址唯一来源）。
- `KrPlatformPolicy`：实现 `IPlatformPolicy`，KR 人员类型 `01/02/03` → 设备用户 ID 前缀 `10/20/30`、人员批次间隔 5 秒（KR 业务口径，不属底座）。
- `KrPlatformSyncModels` / `KrPlatformSyncQueue` / `KrPlatformTaskEnqueuer` / `KrCommandDedup`：KR 回执通道、回执元数据、入队装饰与在途去重（KR 专属）。
- `KrPlatformReceiptMaintenance`：把宿主运维契约（建表 / 回执失败重置）适配到 KR 回执库仓储。
- `DahuaPlatformModule`（根）：只注册平台无关服务，并按 `Platform:Provider` 分派到 `AddKrSettingPlatform`（新增平台在此加分支 + 对应 `XxxPlatformModule`）。

**同步流程（`PlatformSyncOrchestrator.SyncDeviceAsync`）**

```
GetOverviewAsync ── NeedInit? ──▶ IDeviceOperations.InitAsync ──▶ ReportInitAsync
        │
        ▼ 按 overview.Steps 顺序
   Person ──▶ Door ──▶ LeaveSync/LeaveReset ──▶ AcsEvent
     │            │            │                  │
     │            │            │                  └─ 查询设备门禁记录 → JSON → ReportAcsEventAsync（仅直发，不入队）
     │            │            └─ 入队/执行 + 回执
     │            └─ 入队/执行 + 回执
     └─ 按类别 01→02→03 流式批次：每批入队/执行后回执 + Task.Delay(5000)（不可取消）
```

- 每步若 `_queue.Enabled` 则入队（入队失败即时回执失败），否则经 `PlatformCommandApplier` 逐条执行后回执。
- 队列模式每批任务的 KR 回执元数据独立登记在 `KrPlatformReceipts`（KR 回执库，与任务库分离），由 `KrPlatformReceiptJob` 整批回执。详见 [队列模式](queue-mode.md)。
- 平台 HTTP 请求与回执报文口径、5 秒类别节奏、固定失败文案为硬约束，改造前后保持等价，见 [重构与迁移说明](refactor-notes.md)。

### 3.3 宿主 `DahuaMachineDocking.WebApi`

- **HTTP 层**：`Controllers/`（见 [API 接口参考](api-reference.md)）、`Middleware/`（鉴权、异常处理）、`Endpoints/`（健康检查、指标）、`Modules/`（DI 模块注册）、`wwwroot/`（静态页）。
- **定时任务（`Customize/`）**：通用设备侧定时任务均继承 `CronBackgroundService`（NCrontab + `BackgroundService`，`Interlocked` 防重入）：

  | 任务 | Cron 键 / 默认 | 职责 |
  |---|---|---|
  | `DeviceWatchdogJob` | `Crontab:DeviceWatchdog` / `*/3 * * * *` | 主动探活，连续 `MaxFailures`（默认 3）失败判定"假在线"并移出设备池 |
  | `DeviceTimeJob` | `Crontab:DeviceTime` / `*/30 * * * *` | NTP 优先取基准，偏差超 `ToleranceSeconds`（默认 30）才下发校时；受 `Dahua:TimeSync:Enabled` 控制 |

  平台侧定时任务分为平台无关（`Dahua.Platform/Jobs/`）与平台专属（`Dahua.Platform/KrSetting/Jobs/`），均由 `DahuaPlatformModule` / `KrSettingPlatformModule` 注册（继承 `CronBackgroundService`），Cron 键统一为 `Platform:{Provider}:Crontab:{Key}`：

  | 任务 | Cron 键 / 默认 | 职责 |
  |---|---|---|
  | `PlatformDeviceSyncJob` | `Platform:{Provider}:Crontab:SyncDevices` / `*/1 * * * *` | 遍历在线设备调 `PlatformSyncOrchestrator.SyncDeviceAsync`；同时提供手动同步入口（`IPlatformDeviceSyncJob`） |
  | `RemoteServiceConfigCronJob` | `Platform:{Provider}:Crontab:RemoteServiceConfig` / `*/2 * * * *` | 逐台上报"设备→远程主机"绑定，单台失败不中断整轮 |
  | `KrPlatformReceiptJob`（KR 专属） | `Platform:{Provider}:Crontab:PlatformReceipt` / `*/1 * * * *` | 队列模式扫描 KR 回执库 `State=Pending` 登记按批次聚合回执；受 `Platform:KrSetting:QueueMode:Enabled` 控制 |
- **任务与存储**：`Services/Tasks`、`Services/Queue`、`Data/DeviceTaskDbContext`（任务库，Sqlite / MySql / SqlServer）。
- **事件管线（`Services/EventPipeline/`、`Services/Queue/`）**：`DeviceEventBridge` → `SnapEventIngestService`（内存 Channel，回调线程零 IO）→ `SnapEventDispatchWorker` / `SnapEventDispatcher`（落图 + 组 `Events`）→ `AcsEventPublisher`（有界 Channel，满则落 `AcsEventSpool`）→ `AcsEventQueueConsumerService`（`None/MSMQ/RabbitMQ`）→ 事件库入库（按去重键幂等）+ `AcsAlarmForwardService` 转发（仅对真正新增事件）。
  - 详见 [抓拍事件投递链路](event-ingest.md)、[报警转发](alarm-forward.md)、[事件字段映射与去重](event-type-map.md)。
- **鉴权**（`Services/Auth/`、`Middleware/ApiTokenAuthMiddleware`）：AccessToken 机制，见 [API 接口参考 · 认证鉴权](api-reference.md#2-认证鉴权)。
- **配置**（`Options/`、`appsettings.json`、`nlog.config`）：配置节绑定与启动校验。

## 4. 启动流程（`Program.cs`）

```
Directory.SetCurrentDirectory(AppContext.BaseDirectory)   // 相对路径落在程序目录
WebApplication.CreateBuilder(ContentRootPath = AppContext.BaseDirectory)
builder.Services.AddWindowsService(ServiceName = "DahuaMachineDocking")  // 控制台/计划任务下无副作用

// 模块注册（顺序即依赖顺序）
AddDahuaSettings → AddDahuaLogging → AddDahuaSdk → AddDahuaDeviceOps → AddDahuaPlatform
→ AddDahuaSchedule → AddDahuaTasks → AddDahuaEventStore → AddDahuaEventQueue
→ AddDahuaEventPipeline → AddDahuaApiAuth → AddDahuaApi → AddDahuaOptionsValidation

app.Build()
LogHelper.Configure(...)        // 历史 LogHelper 接到 NLog
app.UseDahuaNLog()              // 停机 flush
app.UseDahuaSdk()
app.UseDahuaEvents()
await EnsureDahuaTaskStorageAsync() / EventStorageAsync() / ApiAuthStorageAsync()  // 建表，失败不阻塞宿主
app.UseDahuaApi()
app.UseDahuaApiAuth()
app.MapDahuaApi()
RuntimeInfo.StartedAt           // /health uptime 基准
app.Run()
```

要点：

- 工作目录与内容根都显式指向程序目录，解决 Windows 服务（`C:\Windows\System32`）下相对路径问题；
- `AddWindowsService` 支持 Windows 服务托管，控制台 / 计划任务 / IIS 下无副作用；
- 配置启动校验：枚举非法、缺连接串、关键数值 ≤ 0 会在启动时直接失败并给出明确原因；
- 三种存储（任务库 / 事件库 / 鉴权库）建表失败**不阻塞**宿主启动。

## 5. 部署形态

支持 Windows 服务（推荐）/ 计划任务 / IIS 三种常驻方式，要求开机自启 + 崩溃自动恢复 + 不被回收 + 不随用户注销停止。

- csproj 设 `AspNetCoreHostingModel=OutOfProcess`（IIS 下大华原生 dll 跑在独立 `dotnet` 进程）；
- `DefineConstants=WINDOWS_X64`（原生 dll 为 64 位，`NetSDKStruct` 按指针宽度裁剪结构体，默认 32 位布局会导致人员数组字段错位）；
- `NativeDlls/*.dll`（`dhnetsdk.dll`、`dhconfigsdk.dll`）随 publish 复制到输出目录，必须与程序集同目录；
- 日志统一走 NLog（`nlog.config`），业务日志落 `app.log`，SDK 原生日志单独落 `sdk` 目录。

具体步骤与 IIS 应用池必改项见 [部署说明](../部署说明.md)。

## 6. 配置分层

| 配置节 | 归属 | 用途 |
|---|---|---|
| `Platform:Provider` / `Platform:KrSetting` | 平台 | 适配器选择与平台接口地址（唯一来源） |
| `Dahua:Device` | 底座 | 设备登录凭据、注册地址/端口、抓拍图目录与外链 |
| `Dahua:Logging` | 宿主 | NLog 配置、SDK 日志、保留天数 |
| `Dahua:Time` / `Dahua:TimeSync` | 底座/宿主 | 事件时区与设备校时 |
| `Dahua:DeviceOps` | 底座 | 慢调用阈值、超时、按设备串行、批量上限、错误映射、降级 |
| `Dahua:TaskQueue` | 宿主 | 任务库 Provider 与重试/保留策略 |
| `Dahua:EventStore` / `EventQueue` / `EventReconcile` | 宿主 | 事件库、队列、历史对账 |
| `Dahua:MediaCleanup` | 宿主 | 抓拍图目录清理 |
| `Dahua:ApiAuth` / `Dahua:Cors` | 宿主 | 接口鉴权与 CORS |
| `DeviceRegister` / `DeviceWatchdog` | 底座/宿主 | 监听重试与掉线判定 |
| `Platform:KrSetting:QueueMode` | KrSetting/宿主 | 队列模式开关与回执参数 |
| `AlarmForward` | 宿主 | 事件下游转发目标 |
| `Crontab` | 宿主 | 定时任务表达式 |

完整字段与注释见 `appsettings.json` 与 [README · 配置要点](../README.md#配置要点)。

## 7. 数据流速查

1. **设备上线**：设备主动注册 → SDK 监听 → `OnServiceOnline` 入待处理表 → 后台登录入池 → 开启实时事件监听。
2. **门禁事件**：`OnAnalyzerData` → `DahuaEventMapper` 投影 → `IDeviceEventSink`（宿主 `DeviceEventBridge`）→ 内存 Channel → 落图 + 组包 → 事件队列 → 入库（幂等）+ 报警转发（仅新增事件）。
3. **平台同步**：定时 `PlatformDeviceSyncJob` → `PlatformSyncOrchestrator`（拉取 → 设备执行/入队 → 回执）→ 队列模式由 `KrPlatformReceiptJob` 整批回执。
4. **接口下发**：Controller → 任务入队 → `DeviceTaskExecutor` 经 `IDeviceOperations` 执行 → 结果落任务库，客户端轮询 `GET /api/tasks/{id}`。

---

**相关文档**：[README](../README.md) · [API 接口参考](api-reference.md) · [重构与迁移说明](refactor-notes.md) · [队列模式](queue-mode.md) · [抓拍事件投递](event-ingest.md) · [报警转发](alarm-forward.md) · [部署说明](../部署说明.md)
