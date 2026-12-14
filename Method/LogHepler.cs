using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

/// <summary>
/// 兼容入口：历史代码（<c>Distribute</c> / <c>Customize</c> / SDK 回调 / 静态类）通过它记录日志。
///
/// <para>
/// 输出统一走 <see cref="ILogger"/>，由 <b>NLog</b>（<c>nlog.config</c>）落盘 ——
/// <b>全进程只有一套日志出口</b>，不存在"ILogger 进一处、LogHelper 进另一处"的两套体系。
/// </para>
///
/// <para>
/// 分类（决定落盘目录）：logger 名形如 <c>Legacy</c> / <c>Legacy.&lt;分类&gt;</c>，
/// nlog.config 用 <c>${logger:shortName=true}</c> 取最后一个点之后作目录名，因此
/// <c>Write("SyncDoorData.txt", …)</c> → <c>logs/log/SyncDoorData/&lt;yyyy-MM-dd&gt;/&lt;HH&gt;.log</c>；
/// 不带分类的 <c>Info/Warn/Error</c> → <c>logs/log/Legacy/…</c>。
/// </para>
///
/// <para>
/// Program 配置日志之前（模块注册阶段）的调用会先入队，<see cref="Configure"/> 后补发，
/// 保证启动早期日志不丢。
/// </para>
/// </summary>
public static class LogHelper
{
    /// <summary>默认 logger 名（不带分类时使用）。</summary>
    private const string DefaultLogger = "Legacy";

    /// <summary>分类 logger 名前缀（nlog.config 用 <c>Legacy*</c> 规则命中）。</summary>
    private const string LoggerPrefix = "Legacy";

    /// <summary>启动早期入队的日志（最多缓存条数，防止异常放大）。</summary>
    private static readonly ConcurrentQueue<(string? Category, Action<ILogger> Write)> Pending = new();

    /// <summary>按分类缓存的 logger，避免每条日志都走工厂的锁。</summary>
    private static readonly ConcurrentDictionary<string, ILogger> Loggers = new(StringComparer.Ordinal);

    private static ILoggerFactory? _factory;

    /// <summary>由 Program 在构建宿主后调用一次。</summary>
    /// <param name="factory">日志工厂（其唯一 provider 是 NLog）</param>
    public static void Configure(ILoggerFactory factory)
    {
        // 先清缓存再换工厂：重复 Configure（测试宿主 / 热重载）不会留下旧工厂创建的 logger
        Loggers.Clear();
        _factory = factory;

        while (Pending.TryDequeue(out var item))
        {
            try
            {
                item.Write(Resolve(factory, item.Category));
            }
            catch
            {
                // 补发失败不影响启动
            }
        }
    }

    #region 通用入口（历史调用点，签名保持不变）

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

    #endregion

    #region 按分类写日志（对应原 Common.WriteFile / WriteFileHours）

    /// <summary>
    /// 对应 <c>Common.WriteFile</c>：写入一条业务日志。
    /// 分类取自文件名（去目录、去扩展名），决定落盘子目录。
    /// </summary>
    /// <param name="fileName">文件名（仅用于分类，如 <c>SyncDoorData.txt</c>）</param>
    /// <param name="isAppend">保留参数（NLog 统一追加，不再区分）</param>
    /// <param name="fileContent">日志内容</param>
    public static void Write(string fileName, bool isAppend, string fileContent)
        => Emit(logger => logger.LogInformation("{Message}", fileContent), NormalizeCategory(fileName));

    /// <summary>
    /// 对应 <c>Common.WriteFileHours</c>：写入一条业务日志。
    /// <para>
    /// 与旧实现不同，<b>不再</b>在分类里加"15时"这类小时前缀：
    /// NLog 的文件目标已经按 <c>&lt;HH&gt;.log</c> 分文件，再加前缀只会把目录拆碎。
    /// </para>
    /// </summary>
    /// <param name="fileName">文件名（仅用于分类）</param>
    /// <param name="isAppend">保留参数</param>
    /// <param name="fileContent">日志内容</param>
    public static void WriteHours(string fileName, bool isAppend, string fileContent)
        => Write(fileName, isAppend, fileContent);

    #endregion

    #region 内部实现

    private static void Emit(Action<ILogger> write, string? category = null)
    {
        var factory = _factory;

        if (factory != null)
        {
            write(Resolve(factory, category));
            return;
        }

        // 启动早期：先缓存，避免日志丢失
        if (Pending.Count < 2000)
        {
            Pending.Enqueue((category, write));
        }
    }

    /// <summary>按分类取（并缓存）logger：<c>Legacy</c> / <c>Legacy.&lt;分类&gt;</c>。</summary>
    private static ILogger Resolve(ILoggerFactory factory, string? category)
    {
        string key = string.IsNullOrEmpty(category) ? DefaultLogger : category;

        return Loggers.GetOrAdd(
            key,
            static (name, f) => f.CreateLogger(
                string.Equals(name, DefaultLogger, StringComparison.Ordinal) ? DefaultLogger : LoggerPrefix + "." + name),
            factory);
    }

    /// <summary>把文件名归一化为日志分类：去目录、去扩展名、清掉文件名非法字符与点。</summary>
    private static string? NormalizeCategory(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        string name = Path.GetFileNameWithoutExtension(fileName.Trim());

        // 分类会拼进 NLog 的 logger 名（取最后一个点之后作目录名），这里挡掉非法字符与点
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        name = name.Replace('.', '_');

        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    #endregion
}
