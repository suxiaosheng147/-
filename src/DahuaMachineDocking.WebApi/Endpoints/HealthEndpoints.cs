using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.Auth;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using DahuaMachineDocking.WebApi.Services.Queue;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Endpoints
{
    /// <summary>
    /// 健康检查端点（均不受接口鉴权保护）：
    ///
    /// <list type="bullet">
    /// <item><c>/health/live</c>：进程存活（liveness），恒定 200，不做任何 IO；</item>
    /// <item><c>/health/ready</c>：依赖就绪（readiness）——SDK 已初始化 + 事件库表就绪 +（启用时）鉴权库就绪，
    /// 任一不就绪返回 503；</item>
    /// <item><c>/health</c>：汇总状态（兼容旧探针），含 SDK / 事件库 / 队列 / 任务库 / 设备交互统计。</item>
    /// </list>
    /// </summary>
    public static class HealthEndpoints
    {
        /// <summary>映射健康检查端点。</summary>
        public static IEndpointRouteBuilder MapDahuaHealthEndpoints(this IEndpointRouteBuilder endpoints)
        {
            // liveness：只证明进程还在，不查任何外部依赖
            endpoints.MapGet("/health/live", () => Results.Ok(new
            {
                status = "alive",
                uptimeSeconds = RuntimeInfo.UptimeSeconds,
                utc = DateTimeOffset.UtcNow,
            }))
            .WithTags("9. 健康检查")
            .AllowAnonymous();

            // readiness：依赖是否可用（容器编排用它决定是否接流量）
            endpoints.MapGet("/health/ready", async (
                DahuaSdkService sdk,
                AcsEventStore store,
                ApiClientService authClients,
                IOptions<ApiAuthOptions> authOptions,
                CancellationToken cancellationToken) =>
            {
                var sdkReady = sdk.IsSdkInitialized;
                var storeReady = store.IsSchemaReady;
                var authReady = !authOptions.Value.Enabled || authClients.IsSchemaReady;

                var ready = sdkReady && storeReady && authReady;

                var payload = new
                {
                    status = ready ? "ready" : "not-ready",
                    sdk = sdkReady,
                    eventStore = storeReady,
                    apiAuth = authOptions.Value.Enabled ? authReady : (bool?)null,
                    utc = DateTimeOffset.UtcNow,
                };

                return ready
                    ? Results.Ok(payload)
                    : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
            })
            .WithTags("9. 健康检查")
            .AllowAnonymous();

            // 汇总状态（字段保持与升级前一致，避免已有探针/看板失效）
            endpoints.MapGet("/health", async (
                DeviceManager devices,
                DahuaSdkService sdk,
                AcsEventStore store,
                IEventQueue queue,
                AcsEventPipelineStats stats,
                AcsEventSpool spool,
                AcsTaskQueueOptions taskOptions,
                DeviceOpsStats deviceOps,
                CancellationToken cancellationToken) =>
            {
                var storeStatistics = await store.GetStatisticsAsync(cancellationToken);
                var online = devices.OnlineDeviceSns().ToList();

                return Results.Ok(new
                {
                    status = sdk.IsSdkInitialized ? "healthy" : "degraded",
                    onlineDevices = online.Count,
                    devices = online,
                    sdk = new
                    {
                        initialized = sdk.IsSdkInitialized,
                        listenHandle = sdk.ListenHandle.ToInt64(),
                        listenAddress = sdk.ListenAddress,
                        listenPort = sdk.ListenPort,
                        uptimeSeconds = RuntimeInfo.UptimeSeconds,
                    },
                    eventStore = new
                    {
                        enabled = storeStatistics.Enabled,
                        provider = storeStatistics.Provider,
                        schemaReady = storeStatistics.SchemaReady,
                        totalRows = storeStatistics.TotalRows,
                        lastStoredAt = storeStatistics.LastStoredAt,
                        lastError = storeStatistics.LastError,
                    },
                    queue = stats.ToQueueStatus(queue, queue.QueueName, spool.TotalSpooled, spool.TotalReplayed),
                    taskStore = new
                    {
                        provider = taskOptions.ResolveProvider().ToString(),
                    },
                    deviceOps = deviceOps.Snapshot(3),
                    utc = DateTimeOffset.UtcNow,
                });
            })
            .WithTags("9. 健康检查")
            .AllowAnonymous();

            return endpoints;
        }
    }
}
