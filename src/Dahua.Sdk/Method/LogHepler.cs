using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace DahuaMachineDocking.Sdk.Method
{

/// <summary>
/// 静态日志入口：给静态类 / SDK 回调等无法注入 <see cref="ILogger{T}"/> 的调用点使用。
///
/// <para>
/// 输出统一走 <see cref="ILogger"/>，由 <b>NLog</b>（<c>nlog.config</c>）落盘：
/// <see cref="LogHelper"/> 写 app.log，<see cref="Platform"/> 写 platform.log，
/// 两者与宿主 <see cref="ILogger{T}"/> 共用一套日志管道。
/// </para>
///
/// <para>
/// Program 配置日志之前（模块注册阶段）的调用会先入队，<see cref="Configure"/> 后补发，
/// 保证启动早期日志不丢。
/// </para>
/// </summary>
public static class LogHelper
{
    /// <summary>业务日志 logger 名（落 app.log）。</summary>
    private const string LoggerName = "Legacy";

    /// <summary>平台对接日志 logger 名（NLog 按 Platform* 路由到 platform.log）。</summary>
    private const string PlatformLoggerName = "Platform";

    /// <summary>启动早期入队的日志（最多缓存条数，防止异常放大）。</summary>
    private static readonly ConcurrentQueue<(bool Platform, Action<ILogger> Write)> Pending = new();

    private static ILogger? _logger;
    private static ILogger? _platformLogger;

    /// <summary>由 Program 在构建宿主后调用一次。</summary>
    public static void Configure(ILoggerFactory factory)
    {
        _logger = factory.CreateLogger(LoggerName);
        _platformLogger = factory.CreateLogger(PlatformLoggerName);

        while (Pending.TryDequeue(out var item))
        {
            try
            {
                item.Write(item.Platform ? _platformLogger! : _logger!);
            }
            catch
            {
                // 补发失败不影响启动
            }
        }
    }

    /// <summary>信息级日志</summary>
    public static void Info(string message)
        => Emit(logger => logger.LogInformation("{Message}", message));

    /// <summary>警告级日志</summary>
    public static void Warn(string message)
        => Emit(logger => logger.LogWarning("{Message}", message));

    /// <summary>错误级日志</summary>
    public static void Error(string message)
        => Emit(logger => logger.LogError("{Message}", message));

    /// <summary>错误级日志（带异常堆栈）</summary>
    public static void Error(string message, Exception ex)
        => Emit(logger => logger.LogError(ex, "{Message}", message));

    /// <summary>第三方平台对接日志：单独落 platform.log。</summary>
    public static class Platform
    {
        public static void Info(string message)
            => Emit(logger => logger.LogInformation("{Message}", message), platform: true);

        public static void Warn(string message)
            => Emit(logger => logger.LogWarning("{Message}", message), platform: true);

        public static void Error(string message)
            => Emit(logger => logger.LogError("{Message}", message), platform: true);

        public static void Error(string message, Exception ex)
            => Emit(logger => logger.LogError(ex, "{Message}", message), platform: true);
    }

    private static void Emit(Action<ILogger> write, bool platform = false)
    {
        var logger = platform ? _platformLogger : _logger;

        if (logger != null)
        {
            write(logger);
            return;
        }

        // 启动早期：先缓存，避免日志丢失
        if (Pending.Count < 2000)
        {
            Pending.Enqueue((platform, write));
        }
    }
}
}
