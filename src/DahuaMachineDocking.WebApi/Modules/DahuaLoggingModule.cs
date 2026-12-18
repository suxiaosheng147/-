using System.Text;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.Logging;
using Microsoft.Extensions.Options;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using NLog.Web;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 日志模块：整个进程的日志只走 <b>NLog</b>，另外负责日志配置与目录清理。
    ///
    /// <para>
    /// 做四件事：
    /// 1. 解析日志根目录（<c>Dahua:Logging:Directory</c> → 程序目录下 <c>logs</c>），
    ///    并以 <c>${var:logDir}</c> 注入 NLog 配置；
    /// 2. 加载 <c>nlog.config</c>（缺失/写坏时退回代码内置的等价默认配置，保证日志不会因为配置文件丢了就停掉）；
    /// 3. <c>ClearProviders()</c> 掉内置 Console / Debug / EventSource，再 <c>AddNLogWeb()</c>。
    ///    此后宿主 <c>ILogger&lt;T&gt;</c>、EF Core、Kestrel 与业务侧 <c>LogHelper</c>
    ///    （以及它背后的 <c>Common.WriteFile*</c>）全部由 NLog 决定去向与格式；
    /// 4. 注册日志目录清理后台服务（保留天数）。
    /// </para>
    ///
    /// <para>
    /// 落盘布局：业务日志 <c>logs\log\&lt;类名&gt;\&lt;yyyy-MM-dd&gt;\&lt;HH&gt;.log</c>，
    /// 宿主日志 <c>logs\log\&lt;yyyy-MM-dd&gt;\app.log</c>。
    /// </para>
    /// </summary>
    public static class DahuaLoggingModule
    {
        /// <summary>NLog 变量名：日志根目录（nlog.config 里的 <c>${var:logDir}</c>）。</summary>
        public const string LogDirectoryVariable = "logDir";

        private const string BizLayout =
            "${longdate} [${level:uppercase=true}] ${scopeproperty:traceId:whenEmpty=-} ${message}${onexception:${newline}${exception:format=ToString}}";

        private const string AppLayout =
            "${longdate} [${level:uppercase=true}] ${scopeproperty:traceId:whenEmpty=-} ${logger}: ${message}${onexception:${newline}${exception:format=ToString}}";

        private const string DebugLayout =
            "${level:uppercase=true} ${logger}: ${message}${onexception:${newline}${exception:format=ToString}}";

        /// <summary>
        /// 注册 NLog（必须最先调用，保证启动早期日志也进统一管道）与日志目录清理。
        /// </summary>
        /// <param name="services">服务集合</param>
        /// <param name="configuration">配置</param>
        /// <param name="contentRootPath">内容根目录（用于查找 nlog.config）</param>
        public static IServiceCollection AddDahuaLogging(
            this IServiceCollection services,
            IConfiguration configuration,
            string? contentRootPath = null)
        {
            var options = configuration.GetSection(DahuaLoggingOptions.SectionName).Get<DahuaLoggingOptions>()
                          ?? new DahuaLoggingOptions();

            services.Configure<DahuaLoggingOptions>(configuration.GetSection(DahuaLoggingOptions.SectionName));
            services.AddSingleton(sp => sp.GetRequiredService<IOptions<DahuaLoggingOptions>>().Value);

            // —— 底座：NLog ——
            var logRoot = ResolveLogRoot(options);
            EnsureDirectory(logRoot);

            var nlogConfiguration = LoadConfiguration(contentRootPath, options) ?? CreateDefaultConfiguration();

            // 日志根目录以绝对路径交给 nlog.config 的文件目标
            nlogConfiguration.Variables[LogDirectoryVariable] = logRoot;
            LogManager.Configuration = nlogConfiguration;

            // 清掉 Host 默认的 Console / Debug / EventSource provider：日志出口只剩 NLog
            services.AddLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddNLogWeb();
            });

            // —— 磁盘保护：应用日志（按类分目录）与 SDK 日志按保留天数清理 ——
            services.AddHostedService<LogDirectoryCleanupService>();

            return services;
        }

        /// <summary>
        /// 正常停机时 flush / 关闭 NLog target（进程被强杀时由 NLog 的进程退出钩子兜底）。
        /// </summary>
        /// <param name="app">宿主</param>
        public static WebApplication UseDahuaNLog(this WebApplication app)
        {
            app.Lifetime.ApplicationStopped.Register(LogManager.Shutdown);

            return app;
        }

        #region 日志根目录

        /// <summary>
        /// 日志根目录：<c>Dahua:Logging:Directory</c> 优先，为空则用「程序目录下 logs」。
        /// 相对路径按程序目录解析（服务方式运行时工作目录是 System32，不能用当前目录）。
        /// </summary>
        private static string ResolveLogRoot(DahuaLoggingOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.Directory))
            {
                return Path.Combine(AppContext.BaseDirectory, "logs");
            }

            try
            {
                return Path.GetFullPath(options.Directory, AppContext.BaseDirectory);
            }
            catch (Exception ex)
            {
                // 日志系统自身故障：走 LogHelper（启动期先缓存，Configure 后补发）
                LogHelper.Warn($"[LOG] 日志根目录配置无效（{options.Directory}），改用程序目录：{ex.Message}");
                return Path.Combine(AppContext.BaseDirectory, "logs");
            }
        }

        private static void EnsureDirectory(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
            }
            catch (Exception ex)
            {
                // 目录建不出来时 NLog 首次写入会再试一次
                LogHelper.Warn($"[LOG] 日志目录创建失败：{directory}（{ex.Message}）");
            }
        }

        #endregion

        #region NLog 配置加载

        /// <summary>
        /// 依次在内容根目录、程序目录下找 <c>Dahua:Logging:ConfigFile</c>（默认 <c>nlog.config</c>）。
        /// 找不到或解析失败返回 null，由调用方退回内置默认配置。
        /// </summary>
        private static LoggingConfiguration? LoadConfiguration(string? contentRootPath, DahuaLoggingOptions options)
        {
            string fileName = string.IsNullOrWhiteSpace(options.ConfigFile)
                ? DahuaLoggingOptions.DefaultConfigFile
                : options.ConfigFile.Trim();

            foreach (string candidate in ResolveConfigCandidates(contentRootPath, fileName))
            {
                if (!File.Exists(candidate))
                    continue;

                try
                {
                    return new XmlLoggingConfiguration(candidate);
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"[LOG] NLog 配置解析失败，继续下一个候选项：{candidate}（{ex.Message}）");
                }
            }

            LogHelper.Warn($"[LOG] 未找到可用的 NLog 配置文件（{fileName}），使用内置默认配置。");
            return null;
        }

        private static IEnumerable<string> ResolveConfigCandidates(string? contentRootPath, string fileName)
        {
            if (Path.IsPathRooted(fileName))
            {
                yield return fileName;
                yield break;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 开发时工作目录是项目目录、发布后是站点目录，两者都可能是内容根
            foreach (string? root in new[] { contentRootPath, AppContext.BaseDirectory })
            {
                if (string.IsNullOrWhiteSpace(root))
                    continue;

                string candidate;
                try
                {
                    candidate = Path.GetFullPath(fileName, root);
                }
                catch (Exception)
                {
                    continue;
                }

                if (seen.Add(candidate))
                    yield return candidate;
            }
        }

        /// <summary>与随发布带的 nlog.config 等价的兜底配置：防止配置文件缺失后日志彻底静默。</summary>
        private static LoggingConfiguration CreateDefaultConfiguration()
        {
            var config = new LoggingConfiguration();
            config.Variables[LogDirectoryVariable] = "${basedir}/logs";

            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

            var bizFile = new FileTarget("bizFile")
            {
                FileName = "${var:logDir}/log/${logger:shortName=true}/${date:format=yyyy-MM-dd}/${date:format=HH}.log",
                Layout = BizLayout,
                Encoding = encoding,
                CreateDirs = true,
                KeepFileOpen = true,
            };

            var appFile = new FileTarget("appFile")
            {
                FileName = "${var:logDir}/log/${date:format=yyyy-MM-dd}/app.log",
                Layout = AppLayout,
                Encoding = encoding,
                CreateDirs = true,
                KeepFileOpen = true,
            };

            // 与 nlog.config 一致：磁盘写在后台线程，队列满时丢日志保吞吐（不阻塞业务线程）
            var bizAsync = new AsyncTargetWrapper("bizAsync", bizFile)
            {
                QueueLimit = 20000,
                BatchSize = 200,
                OverflowAction = AsyncTargetWrapperOverflowAction.Discard,
            };
            var appAsync = new AsyncTargetWrapper("appAsync", appFile)
            {
                QueueLimit = 20000,
                BatchSize = 200,
                OverflowAction = AsyncTargetWrapperOverflowAction.Discard,
            };

            var console = new ConsoleTarget("console") { Layout = AppLayout };
            var debugger = new DebuggerTarget("debugger") { Layout = DebugLayout };

            config.AddTarget(bizAsync);
            config.AddTarget(appAsync);
            config.AddTarget(console);
            config.AddTarget(debugger);

            // 业务日志（LogHelper 门面，logger 名 Legacy / Legacy.<分类>）：文件 + 控制台
            config.AddRule(NLog.LogLevel.Info, NLog.LogLevel.Fatal, bizAsync, "Legacy*");
            config.AddRule(NLog.LogLevel.Info, NLog.LogLevel.Fatal, console, "Legacy*", final: true);

            // 宿主日志：文件 + 控制台（级别同时受 appsettings.json 的 Logging:LogLevel 过滤）
            config.AddRule(NLog.LogLevel.Info, NLog.LogLevel.Fatal, appAsync);
            config.AddRule(NLog.LogLevel.Info, NLog.LogLevel.Fatal, console);

            // 本地调试：Debug 级别只进 VS 输出窗口，不落盘
            config.AddRule(NLog.LogLevel.Debug, NLog.LogLevel.Fatal, debugger);

            return config;
        }

        #endregion
    }
}
