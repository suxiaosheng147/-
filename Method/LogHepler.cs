using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

/// <summary>
/// 兼容入口：历史代码（<c>Distribute</c> / <c>Customize</c> / SDK 回调 / 静态类）通过它记录日志。
///
/// <para>
/// 输出统一走 <see cref="ILogger"/>，由 <c>Microsoft.Extensions.Logging.Log4Net</c> 落到
/// <c>log4net.config</c> 定义的 appender —— <b>全进程只有一套日志出口</b>，不再有
/// "ILogger 进控制台、LogHelper 进文件"的两套体系。
/// </para>
/// <para>
/// Program 配置日志之前（模块注册阶段）的调用会先入队，<see cref="Configure"/> 后补发，
/// 保证启动早期日志不丢。
/// </para>
/// </summary>
public static class LogHelper
{
    private static readonly ConcurrentQueue<Action<ILogger>> Pending = new();

    private static ILogger? _logger;

    /// <summary>由 Program 在构建宿主后调用一次。</summary>
    public static void Configure(ILoggerFactory factory)
    {
        _logger = factory.CreateLogger("Legacy");

        while (Pending.TryDequeue(out var write))
        {
            try
            {
                write(_logger);
            }
            catch
            {
                // 补发失败不影响启动
            }
        }
    }

    public static void Info(string message)
        => Emit(logger => logger.LogInformation("{Message}", message));

    public static void Warn(string message)
        => Emit(logger => logger.LogWarning("{Message}", message));

    public static void Error(string message)
        => Emit(logger => logger.LogError("{Message}", message));

    public static void Error(string message, Exception ex)
        => Emit(logger => logger.LogError(ex, "{Message}", message));

    private static void Emit(Action<ILogger> write)
    {
        var logger = _logger;

        if (logger != null)
        {
            write(logger);
            return;
        }

        // 启动早期：先缓存，避免日志丢失（限制长度防止异常放大）
        if (Pending.Count < 2000)
        {
            Pending.Enqueue(write);
        }
    }
}
