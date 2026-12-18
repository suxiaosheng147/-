using DahuaMachineDocking.WebApi.DeviceOps;
using DahuaMachineDocking.WebApi.Services;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using DahuaMachineDocking.WebApi.Services.Queue;
using System.Globalization;
using System.Text;

namespace DahuaMachineDocking.WebApi.Endpoints
{
    /// <summary>
    /// Prometheus 文本格式指标（<c>/metrics</c>，不受接口鉴权保护）。
    ///
    /// <para>
    /// 只暴露进程内已有统计 + 一次轻量查询（事件行数 / 任务计数），
    /// 不引入额外依赖；采集频率建议 15~60 秒。
    /// </para>
    /// </summary>
    public static class MetricsEndpoints
    {
        private const string ContentType = "text/plain; version=0.0.4; charset=utf-8";

        /// <summary>映射 <c>/metrics</c>。</summary>
        public static IEndpointRouteBuilder MapDahuaMetricsEndpoints(this IEndpointRouteBuilder endpoints)
        {
            endpoints.MapGet("/metrics", async (
                DeviceManager devices,
                DeviceOpsStats deviceOps,
                AcsEventStore store,
                DeviceTaskQueue taskQueue,
                IEventQueue queue,
                AcsEventPipelineStats pipelineStats,
                AcsEventSpool spool,
                CancellationToken cancellationToken) =>
            {
                var builder = new StringBuilder(2048);

                // ---- 设备 ----
                AppendGauge(builder, "dahua_devices_online", "在线设备数", devices.OnlineCount);

                // ---- 设备交互 ----
                AppendCounter(builder, "dahua_device_ops_total", "设备调用总次数", deviceOps.Total);
                AppendCounter(builder, "dahua_device_ops_failed", "设备调用失败次数", deviceOps.Failed);
                AppendCounter(builder, "dahua_device_ops_slow_total", "慢调用次数（超过阈值）", deviceOps.SlowCalls);

                var errors = deviceOps.Errors;
                if (errors.Count > 0)
                {
                    AppendHelp(builder, "dahua_device_ops_errors", "设备调用失败分类计数", "counter");

                    foreach (var (code, count) in errors.OrderBy(pair => pair.Key.ToString()))
                    {
                        builder.Append("dahua_device_ops_errors{code=\"")
                            .Append(code.ToString())
                            .Append("\"} ")
                            .AppendLine(Format(count));
                    }
                }

                // ---- 任务 ----
                var taskStatistics = await taskQueue.StatisticsAsync(cancellationToken);
                AppendHelp(builder, "dahua_tasks", "任务数量（按状态）", "gauge");
                AppendLabeled(builder, "dahua_tasks", "status", "pending", taskStatistics.Pending);
                AppendLabeled(builder, "dahua_tasks", "status", "running", taskStatistics.Running);
                AppendLabeled(builder, "dahua_tasks", "status", "succeeded", taskStatistics.Succeeded);
                AppendLabeled(builder, "dahua_tasks", "status", "failed", taskStatistics.Failed);
                AppendLabeled(builder, "dahua_tasks", "status", "canceled", taskStatistics.Canceled);

                // ---- 事件库 ----
                var storeStatistics = await store.GetStatisticsAsync(cancellationToken);
                AppendGauge(builder, "dahua_events_rows", "事件库总行数", storeStatistics.TotalRows ?? 0);
                AppendCounter(builder, "dahua_events_inserted", "本进程事件入库行数", storeStatistics.Inserted);
                AppendCounter(builder, "dahua_events_duplicates", "本进程重复事件跳过行数", storeStatistics.Duplicates);
                AppendCounter(builder, "dahua_events_failed", "本进程事件入库失败行数", storeStatistics.Failed);

                // ---- 事件队列 / 管道 ----
                var queueStatus = pipelineStats.ToQueueStatus(queue, queue.QueueName, spool.TotalSpooled, spool.TotalReplayed);

                AppendHelp(builder, "dahua_event_queue", "事件队列各阶段计数", "counter");
                AppendLabeled(builder, "dahua_event_queue", "stage", "published", queueStatus.Published);
                AppendLabeled(builder, "dahua_event_queue", "stage", "publish_failed", queueStatus.PublishFailed);
                AppendLabeled(builder, "dahua_event_queue", "stage", "consumed", queueStatus.Consumed);
                AppendLabeled(builder, "dahua_event_queue", "stage", "consume_failed", queueStatus.ConsumeFailed);
                AppendLabeled(builder, "dahua_event_queue", "stage", "forwarded", queueStatus.Forwarded);
                AppendLabeled(builder, "dahua_event_queue", "stage", "forward_skipped", queueStatus.ForwardSkipped);
                AppendLabeled(builder, "dahua_event_queue", "stage", "forward_duplicates", queueStatus.ForwardDuplicates);
                AppendLabeled(builder, "dahua_event_queue", "stage", "forward_failed", queueStatus.ForwardFailed);
                AppendLabeled(builder, "dahua_event_queue", "stage", "dead_lettered", queueStatus.DeadLettered);
                AppendLabeled(builder, "dahua_event_queue", "stage", "spooled", queueStatus.Spooled);
                AppendLabeled(builder, "dahua_event_queue", "stage", "replayed", queueStatus.Replayed);

                AppendGauge(builder, "dahua_event_queue_ready", "事件队列是否可用（1=可用）", queueStatus.Ready ? 1 : 0);

                return Results.Text(builder.ToString(), ContentType);
            })
            .WithTags("9. 健康检查")
            .AllowAnonymous();

            return endpoints;
        }

        private static void AppendGauge(StringBuilder builder, string name, string help, long value)
        {
            AppendHelp(builder, name, help, "gauge");
            builder.Append(name).Append(' ').AppendLine(Format(value));
        }

        private static void AppendCounter(StringBuilder builder, string name, string help, long value)
        {
            AppendHelp(builder, name, help, "counter");
            builder.Append(name).Append(' ').AppendLine(Format(value));
        }

        private static void AppendHelp(StringBuilder builder, string name, string help, string type)
        {
            builder.Append("# HELP ").Append(name).Append(' ').AppendLine(help);
            builder.Append("# TYPE ").Append(name).Append(' ').AppendLine(type);
        }

        private static void AppendLabeled(StringBuilder builder, string name, string label, string value, long count)
            => builder.Append(name)
                .Append('{').Append(label).Append("=\"").Append(value).Append("\"} ")
                .AppendLine(Format(count));

        private static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
