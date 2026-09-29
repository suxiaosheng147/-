using log4net;
using log4net.Config;
using System.Reflection;

public class LogHelper
{
    public static readonly ILog log;

    static LogHelper()
    {
        try
        {
            // 1. 获取入口程序集
            var entryAssembly = Assembly.GetEntryAssembly();
            if (entryAssembly == null)
            {
                log = LogManager.GetLogger(typeof(LogHelper));
                return;
            }

            // 2. 使用 LogManager.GetRepository 获取仓库（注意：3.x 版本推荐直接使用此重载）
            var log4netRepository = LogManager.GetRepository(entryAssembly);

            // 3. 使用绝对路径配置
            string log4netConfigPath = Path.Combine(AppContext.BaseDirectory, "log4net.config");
            var configFile = new FileInfo(log4netConfigPath);

            if (configFile.Exists)
            {
                XmlConfigurator.Configure(log4netRepository, configFile);
            }
            else
            {
                // 兜底：如果配置文件不存在，使用基础配置（仅输出到控制台）
                BasicConfigurator.Configure(log4netRepository);
                Console.Error.WriteLine($"[LogHelper] 警告：未找到 log4net.config 文件，已使用基础配置。路径：{log4netConfigPath}");
            }

            // 4. 获取 Logger 实例
            log = LogManager.GetLogger(entryAssembly, typeof(LogHelper).FullName);
        }
        catch (Exception initEx)
        {
            // 初始化失败时，输出错误信息，避免异常逃逸
            Console.Error.WriteLine($"[LogHelper] log4net 初始化失败：{initEx}");
            log = null; // 方法内部已做空值检查
        }
    }

    public static void Info(string message)
    {
        if (log != null && log.IsInfoEnabled)
        {
            log.Info(message);
        }
    }

    public static void Error(string message)
    {
        if (log != null && log.IsErrorEnabled)
        {
            log.Error(message);
        }
    }

    public static void Error(string message, Exception ex)
    {
        if (log != null && log.IsErrorEnabled)
        {
            log.Error(message, ex);
        }
    }
}