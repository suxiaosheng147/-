using DahuaMachineDocking;
using DahuaMachineDocking.Customize;
using DahuaMachineDocking.WebApi.Data;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Services;
using ISUPSDK.NETCore.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

// Windows 服务 / 计划任务方式下，进程的工作目录不是程序目录（服务是 C:\Windows\System32）。
// 统一切到程序目录：保证所有相对路径（log4net 日志等）都落在程序目录下。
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

#region 配置绑定与解密

var settings = builder.Configuration.GetSection("Settings").Get<Settings>() ?? new Settings();

try
{
    if (!string.IsNullOrWhiteSpace(settings.WebCheckCode))
    {
        // 解密密钥可在配置中覆盖，默认沿用原项目
        string key = string.IsNullOrWhiteSpace(settings.WebCheckCodeKey) ? "7ijn5tgb" : settings.WebCheckCodeKey!;
        settings.WebCheckCode1 = Common.Decrypt(settings.WebCheckCode!, key);
    }
}
catch (Exception ex)
{
    LogHelper.Error("WebCheckCode 解密失败：", ex);
    settings.WebCheckCode1 = settings.WebCheckCode ?? string.Empty;
}

builder.Services.AddSingleton(settings);

#endregion

#region 设备接入与定时任务

builder.Services.AddSingleton<DeviceManager>();
builder.Services.AddSingleton<DahuaSdkService>();

// 长驻服务：停机时给 SDK 留足时间逐台 Logout 再做 Cleanup（默认 5 秒往往不够）
builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(30);
});

// 设备主动注册接入（SDK 初始化 + ListenServer 监听）
builder.Services.AddHostedService<DahuaSdkHostedService>();

// Customize：设备信息同步定时任务（人员/卡/人脸/门禁/请假）
// 注意：AddHostedService<T>() 只把 T 注册为 IHostedService，不会注册 T 本身。
// 这里先按具体类型注册单例、再作为后台服务启动，DeviceController 才能注入它手动触发同步。
builder.Services.AddSingleton<DeviceSyncJob>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DeviceSyncJob>());

// 定时考勤记录回补
builder.Services.AddHostedService<AttendanceJob>();

// 设备看门狗：周期主动探活，兜住"掉线回调丢失导致假在线"
builder.Services.AddHostedService<DeviceWatchdogJob>();

#endregion

#region 任务存储与消息队列（SQLite / SQL Server）

var storageProvider = builder.Configuration["TaskStorage:Provider"] ?? "Sqlite";
var storageConnection = builder.Configuration["TaskStorage:ConnectionString"];

builder.Services.AddDbContextFactory<DeviceTaskDbContext>(options =>
{
    if (string.Equals(storageProvider, "SqlServer", StringComparison.OrdinalIgnoreCase))
    {
        options.UseSqlServer(string.IsNullOrWhiteSpace(storageConnection)
            ? "Server=.;Database=DahuaTasks;Trusted_Connection=True;TrustServerCertificate=True"
            : storageConnection);
    }
    else
    {
        options.UseSqlite(string.IsNullOrWhiteSpace(storageConnection)
            ? $"Data Source={Path.Combine(AppContext.BaseDirectory, "dahua-tasks.db")}"
            : storageConnection);
    }
});

builder.Services.AddSingleton<DeviceTaskQueue>();
builder.Services.AddSingleton<DeviceTaskExecutor>();

// 设备消息任务消费者（下发类接口入队后由它落地下发）
builder.Services.AddHostedService<DeviceTaskWorker>();

#endregion

#region Web API

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "大华设备对接服务 API",
        Version = "v1",
        Description = "设备主动注册接入 → 人员/卡/人脸/门禁下发（消息任务模式，返回 TaskId）→ 实时事件监听上传 → 定时考勤记录回补。" +
                      "所有下发类接口均必须携带设备标识 DeviceSn。"
    });

    var xmlPath = Path.Combine(AppContext.BaseDirectory, "DahuaMachineDocking.WebApi.xml");
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }
});

// 统一模型校验失败：同样走 OutputModel，HTTP 200，业务结果由 Status 表达
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var message = string.Join("；", context.ModelState
            .Where(kv => kv.Value?.Errors.Count > 0)
            .Select(kv => kv.Value!.Errors.First().ErrorMessage));

        return new OkObjectResult(
            OutputModel.Fail(string.IsNullOrWhiteSpace(message) ? "参数校验失败" : message));
    };
});

var app = builder.Build();

// 初始化任务存储（首次运行自动建表）
using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DeviceTaskDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();
    await db.Database.EnsureCreatedAsync();
    LogHelper.Info($"任务存储已就绪：{storageProvider}");
}

// 统一异常兜底：未捕获异常返回统一结构（HTTP 500 表示服务端错误）
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
    var error = feature?.Error ?? new Exception("未知错误");

    LogHelper.Error("请求处理未捕获异常：", error);

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/json; charset=utf-8";
    await context.Response.WriteAsJsonAsync(OutputModel.Fail($"服务内部错误：{error.Message}"));
}));

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "大华设备对接服务 API v1");
    c.RoutePrefix = "swagger";
});

app.MapControllers();

// 健康检查
app.MapGet("/", () => Results.Ok(new { Service = "DahuaMachineDocking.WebApi", Status = "Running", Time = DateTime.Now }));

LogHelper.Info("大华设备对接服务已启动");

app.Run();

#endregion
