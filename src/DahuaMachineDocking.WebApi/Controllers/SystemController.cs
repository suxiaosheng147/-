using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using DahuaMachineDocking.WebApi.Services.Queue;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 系统状态：SDK 运行情况 + 事件管道摘要（便于运维一眼看全）。
    /// </summary>
    [ApiController]
    [Route("api/system")]
    [Tags("系统")]
    [Produces("application/json")]
    public sealed class SystemController : ControllerBase
    {
        private readonly DeviceManager _devices;
        private readonly DahuaSdkService _sdk;
        private readonly AcsEventStore _eventStore;
        private readonly AcsEventPipelineStats _stats;
        private readonly AcsEventSpool _spool;
        private readonly IEventQueue _queue;
        private readonly AcsTaskQueueOptions _taskOptions;
        private readonly AcsEventStoreOptions _eventOptions;
        private readonly DeviceOpsStats _deviceOpsStats;
        private readonly DeviceCapabilities _capabilities;

        public SystemController(
            DeviceManager devices,
            DahuaSdkService sdk,
            AcsEventStore eventStore,
            AcsEventPipelineStats stats,
            AcsEventSpool spool,
            IEventQueue queue,
            AcsTaskQueueOptions taskOptions,
            AcsEventStoreOptions eventOptions,
            DeviceOpsStats deviceOpsStats,
            DeviceCapabilities capabilities)
        {
            _devices = devices;
            _sdk = sdk;
            _eventStore = eventStore;
            _stats = stats;
            _spool = spool;
            _queue = queue;
            _taskOptions = taskOptions;
            _eventOptions = eventOptions;
            _deviceOpsStats = deviceOpsStats;
            _capabilities = capabilities;
        }

        /// <summary>SDK 与事件管道状态。</summary>
        [HttpGet("sdk")]
        public async Task<ApiResponse<object>> SdkStatus(CancellationToken cancellationToken)
        {
            var storeStatistics = await _eventStore.GetStatisticsAsync(cancellationToken);
            var online = _devices.OnlineDeviceSns().ToList();

            return ApiResponse<object>.Ok(new
            {
                sdk = new
                {
                    initialized = _sdk.IsSdkInitialized,
                    listenHandle = _sdk.ListenHandle.ToInt64(),
                    listenAddress = _sdk.ListenAddress,
                    listenPort = _sdk.ListenPort,
                    onlineDevices = online.Count,
                    devices = online,
                    uptimeSeconds = RuntimeInfo.UptimeSeconds,
                },
                eventStore = new
                {
                    enabled = storeStatistics.Enabled,
                    provider = storeStatistics.Provider,
                    schemaReady = storeStatistics.SchemaReady,
                    totalRows = storeStatistics.TotalRows,
                    inserted = storeStatistics.Inserted,
                    duplicates = storeStatistics.Duplicates,
                    failed = storeStatistics.Failed,
                    lastStoredAt = storeStatistics.LastStoredAt,
                    lastError = storeStatistics.LastError,
                    tableName = storeStatistics.TableName,
                    retentionDays = _eventOptions.RetentionDays,
                },
                queue = _stats.ToQueueStatus(_queue, _queue.QueueName, _spool.TotalSpooled, _spool.TotalReplayed),
                taskStore = new
                {
                    provider = _taskOptions.ResolveProvider().ToString(),
                    maxAttempts = _taskOptions.MaxAttempts,
                    offlineRetrySeconds = _taskOptions.OfflineRetrySeconds,
                    completedRetentionDays = _taskOptions.CompletedRetentionDays,
                    maxRetained = _taskOptions.MaxRetained,
                },
                deviceOps = _deviceOpsStats.Snapshot(),
                capabilities = _capabilities.Snapshot(),
            });
        }
    }
}
