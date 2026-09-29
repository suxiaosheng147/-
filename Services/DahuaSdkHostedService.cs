namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 托管大华 SDK 服务：应用启动时初始化 SDK 并开启设备主动注册监听，应用停止时释放资源。
    /// </summary>
    public sealed class DahuaSdkHostedService : BackgroundService
    {
        private readonly DahuaSdkService _sdkService;
        private readonly ILogger<DahuaSdkHostedService> _logger;

        public DahuaSdkHostedService(DahuaSdkService sdkService, ILogger<DahuaSdkHostedService> logger)
        {
            _sdkService = sdkService;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _sdkService.Start();

            try
            {
                // 监听服务由 SDK 内部线程驱动，这里只需保持宿主存活
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // 应用正常停止
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("正在停止大华 SDK 服务（逐台注销设备 + 清理 SDK）…");

            try
            {
                // Dispose 内部要逐台 Logout，设备多时可能耗时；给它一个上限，避免拖住宿主停机
                var disposeTask = Task.Run(_sdkService.Dispose, CancellationToken.None);
                var finished = await Task.WhenAny(disposeTask, Task.Delay(TimeSpan.FromSeconds(25)));

                if (finished != disposeTask)
                {
                    _logger.LogWarning("大华 SDK 清理超时（25 秒），剩余资源交由进程退出回收");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "停止大华 SDK 服务时异常");
            }

            await base.StopAsync(cancellationToken);
        }
    }
}
