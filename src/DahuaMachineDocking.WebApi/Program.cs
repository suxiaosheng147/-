using DahuaMachineDocking.WebApi.Modules;
using DahuaMachineDocking.WebApi.Services;

// ---------------------------------------------------------------------------------------------
// 大华设备对接 Web API
//
// 这里只做编排：按依赖顺序注册模块 → 装配管道 → 启动。
//   DahuaSettingsModule        业务配置（Settings 节 + WebCheckCode 解密）
//   DahuaLoggingModule         日志配置 + 目录清理
//   DahuaSdkModule             SDK 生命周期 + 设备池
//   DahuaDeviceOpsModule       设备交互门面（会话串行/超时/错误分类/能力）
//   DahuaScheduleModule        定时任务（同步 / 考勤回补 / 看门狗 / 校时 / 媒体清理）
//   DahuaTaskModule            异步下发任务（任务库 + 队列 + 执行器 + 队列模式平台回执）
//   DahuaEventStoreModule      事件库（三 Provider）
//   DahuaEventQueueModule      事件队列（None / Msmq / RabbitMq）+ Spool
//   DahuaEventPipelineModule   事件消费 / 转发 / 历史对账
//   DahuaApiAuthModule         接口鉴权
//   DahuaApiModule             Web 宿主（CORS / JSON / Swagger / 异常 / 静态文件）
//
// 设备交互层（NetSDKCS、Distribute/*、Customize/SyncInformation）不在改造范围内：
// 设备侧参数、报文格式、UserID 规则与时间修正保持原样。
// ---------------------------------------------------------------------------------------------

// Windows 服务 / 计划任务方式下，进程的工作目录不是程序目录（服务是 C:\Windows\System32）。
// 统一切到程序目录：保证所有相对路径（NLog 日志、任务库等）都落在程序目录下。
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

// 显式指定内容根，确保 appsettings.json 等文件按程序目录查找。
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

// 作为 Windows 服务运行时的托管支持（设置内容根 + 写 Windows 事件日志）；
// 以控制台或计划任务方式运行时无副作用。
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "DahuaMachineDocking";
});

// 日志：全进程统一走 NLog（nlog.config）—— 业务日志（ILogger 与 LogHelper）落 app.log，
// SDK 原生日志单独落 sdk 目录。模块内部会 ClearProviders() + AddNLogWeb()。
#region 模块注册（顺序即依赖顺序）

// 配置与日志：无依赖，最先
builder.Services.AddDahuaSettings(builder.Configuration);
builder.Services.AddDahuaLogging(builder.Configuration, builder.Environment.ContentRootPath);

// 仓储层：三套独立数据库（任务库 / 事件库 / 鉴权库）的 DbContext 工厂与仓储
builder.Services.AddDahuaRepositories(builder.Configuration);

// 设备接入：SDK 生命周期 + 设备池
builder.Services.AddDahuaSdk(builder.Configuration);

// 设备交互门面：依赖设备池（会话句柄每次实时取）
builder.Services.AddDahuaDeviceOps(builder.Configuration);

// 平台对接：统一平台契约 + KrSetting 适配器 + 通用同步编排
builder.Services.AddDahuaPlatform(builder.Configuration);

// 定时任务：依赖设备池 + 门面 + 平台编排
builder.Services.AddDahuaSchedule(builder.Configuration);

// 下发任务：依赖门面（任务执行走 DeviceOps）
builder.Services.AddDahuaTasks(builder.Configuration);

// 事件：库 → 队列 → 管道（管道依赖前两者）
DahuaMachineDocking.WebApi.Modules.DahuaEventStoreModule.AddDahuaEventStore(builder.Services, builder.Configuration);
DahuaMachineDocking.WebApi.Modules.DahuaEventQueueModule.AddDahuaEventQueue(builder.Services, builder.Configuration);
builder.Services.AddDahuaEventPipeline(builder.Configuration);

// 宿主：鉴权在控制器映射之前挂中间件
builder.Services.AddDahuaApiAuth(builder.Configuration);
builder.Services.AddDahuaApi(builder.Configuration);

// 配置启动校验：枚举非法 / 缺连接串 / 关键数值 ≤ 0 会在启动时直接失败并给出明确原因
builder.Services.AddDahuaOptionsValidation(builder.Configuration);

#endregion

var app = builder.Build();

// 把历史 LogHelper 接到统一日志出口（启动早期入队的日志在这里补发）
LogHelper.Configure(app.Services.GetRequiredService<ILoggerFactory>());

// NLog：停机时 flush / 关闭 target（进程被强杀时由 NLog 的退出钩子兜底）
app.UseDahuaNLog();

app.UseDahuaSdk();
app.UseDahuaEvents();

// 存储建表（任务库 / 事件库 / 鉴权库）；失败不阻塞宿主
await app.EnsureDahuaTaskStorageAsync();
await app.EnsureDahuaEventStorageAsync();
await app.EnsureDahuaApiAuthStorageAsync();

app.UseDahuaApi();
app.UseDahuaApiAuth();
app.MapDahuaApi();

// 记录进程启动时间（/health 的 uptime 以此为准，避免首次请求时才初始化）
_ = RuntimeInfo.StartedAt;

LogHelper.Info("大华设备对接服务已启动");

app.Run();
