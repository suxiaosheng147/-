using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.EventPipeline;
using DahuaMachineDocking.WebApi.Services.Queue;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 门禁事件库接口：状态、查询、详情、维度分布、手工补录、抓拍图。
    ///
    /// <para>
    /// 事件由三条通道写入：SDK 实时回调、历史对账补漏、手工补录；
    /// 三者的去重键一致，因此同一事件只会入库一行。
    /// </para>
    /// </summary>
    [ApiController]
    [Route("api/events")]
    [Tags("门禁事件")]
    [Produces("application/json")]
    public sealed class EventsController : ControllerBase
    {
        private static readonly JsonSerializerOptions ManualJsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly AcsEventStore _store;
        private readonly Settings _settings;
        private readonly AcsEventStoreOptions _storeOptions;
        private readonly AcsEventPublisher _publisher;
        private readonly IEventQueue _queue;
        private readonly AcsEventPipelineStats _stats;
        private readonly AcsEventSpool _spool;
        private readonly AcsEventReconcileService _reconcile;
        private readonly SnapEventIngestService _snapIngest;
        private readonly ILogger<EventsController> _logger;

        public EventsController(
            AcsEventStore store,
            Settings settings,
            IOptions<AcsEventStoreOptions> storeOptions,
            AcsEventPublisher publisher,
            IEventQueue queue,
            AcsEventPipelineStats stats,
            AcsEventSpool spool,
            AcsEventReconcileService reconcile,
            SnapEventIngestService snapIngest,
            ILogger<EventsController> logger)
        {
            _store = store;
            _settings = settings;
            _storeOptions = storeOptions.Value;
            _publisher = publisher;
            _queue = queue;
            _stats = stats;
            _spool = spool;
            _reconcile = reconcile;
            _snapIngest = snapIngest;
            _logger = logger;
        }

        /// <summary>图片 URL 前缀：优先事件库配置，其次沿用 Settings:PictureUrl。</summary>
        private string? PictureUrlPrefix
            => string.IsNullOrWhiteSpace(_storeOptions.PictureUrlPrefix)
                ? _settings.PictureUrl
                : _storeOptions.PictureUrlPrefix;

        /// <summary>事件管道状态（库状态；队列状态在 B‑2 接入后填充）。</summary>
        [HttpGet("status")]
        public async Task<ApiResponse<AcsEventPipelineStatus>> Status(CancellationToken cancellationToken)
        {
            var statistics = await _store.GetStatisticsAsync(cancellationToken);

            return ApiResponse<AcsEventPipelineStatus>.Ok(new AcsEventPipelineStatus
            {
                Store = statistics,
                Queue = _stats.ToQueueStatus(_queue, _queue.QueueName, _spool.TotalSpooled, _spool.TotalReplayed),
                SnapIngest = _snapIngest.GetStatus(),
            });
        }

        /// <summary>按条件查询已入库事件（分页，最新在前）。</summary>
        [HttpGet]
        public async Task<ApiResponse<AcsEventQueryResult>> Query(
            [FromQuery] AcsEventQuery query,
            CancellationToken cancellationToken)
        {
            EnsureStoreReady();

            var (items, total) = await _store.QueryAsync(query, cancellationToken);

            var dtos = items
                .Select(record => AcsEventRecordDto.From(record, PictureUrlPrefix, query.IncludePayload))
                .ToList();

            return ApiResponse<AcsEventQueryResult>.Ok(new AcsEventQueryResult
            {
                Total = total,
                Count = dtos.Count,
                Items = dtos,
            });
        }

        /// <summary>按主键查询单条事件。</summary>
        [HttpGet("{id:long}")]
        public async Task<ActionResult<ApiResponse<AcsEventRecordDto>>> GetById(
            long id,
            [FromQuery] bool includePayload = true,
            CancellationToken cancellationToken = default)
        {
            EnsureStoreReady();

            var record = await _store.GetByIdAsync(id, cancellationToken);
            if (record == null)
            {
                return NotFound(ApiResponse<AcsEventRecordDto>.Fail(
                    StatusCodes.Status404NotFound,
                    $"事件不存在：{id}"));
            }

            return Ok(ApiResponse<AcsEventRecordDto>.Ok(
                AcsEventRecordDto.From(record, PictureUrlPrefix, includePayload)));
        }

        /// <summary>维度分布（设备 / 通道 / 开门方式 / 进出方向 / 失败操作码），前端筛选用</summary>
        [HttpGet("facets")]
        public async Task<ApiResponse<AcsEventFacets>> Facets(
            [FromQuery] int limit = 50,
            CancellationToken cancellationToken = default)
        {
            EnsureStoreReady();

            var facets = await _store.GetFacetsAsync(limit, cancellationToken);
            return ApiResponse<AcsEventFacets>.Ok(facets);
        }

        /// <summary>
        /// 手工补录事件（排障 / 补历史用）。请求体支持单个对象或对象数组；
        /// <c>force=true</c> 时跳过去重，允许写入重复行。
        /// </summary>
        [HttpPost("manual")]
        public async Task<ApiResponse<AcsManualEventResult>> Manual(
            [FromBody] JsonElement body,
            [FromQuery] bool directToStore = false,
            CancellationToken cancellationToken = default)
        {
            EnsureStoreReady();

            var requests = ParseManualRequests(body);
            var envelopes = requests.Select(AcsEventEnvelope.FromManual).ToList();

            // 默认走事件管道（队列 → 消费者 → 入库 + 转发），与 SDK 回调同一条链路
            if (!directToStore)
            {
                var accepted = envelopes.Count(envelope => _publisher.Publish(envelope));

                LogHelper.Info($"手工补录事件（经队列）：收到 {requests.Count} 条，投递 {accepted} 条");

                return ApiResponse<AcsManualEventResult>.Ok(new AcsManualEventResult
                {
                    Received = requests.Count,
                    Queued = true,
                    Error = accepted == envelopes.Count
                        ? null
                        : "部分事件内存缓冲已满，已转落盘，稍后自动重放",
                });
            }

            // directToStore=true：绕过队列直接入库（队列不可用时的应急通道）
            var result = await _store.AddBatchAsync(
                envelopes.Select(envelope => envelope.ToRecord()).ToList(),
                cancellationToken);

            if (result.Inserted > 0)
            {
                LogHelper.Info($"手工补录事件（直入库）：收到 {requests.Count} 条，入库 {result.Inserted} 条，重复跳过 {result.Skipped} 条");
            }

            return ApiResponse<AcsManualEventResult>.Ok(new AcsManualEventResult
            {
                Received = requests.Count,
                Inserted = result.Inserted,
                Skipped = result.Skipped,
                Error = result.Error,
            });
        }

        /// <summary>
        /// 手动触发历史对账补漏：不传时间区间时按增量窗口（上次对账 − Overlap → 现在）。
        /// </summary>
        /// <param name="from">区间起点（可选）。</param>
        /// <param name="to">区间终点（可选）。</param>
        /// <param name="maxPages">单设备最多批次（每批 20 条，默认取配置）。</param>
        /// <param name="deviceId">只对指定设备补漏（可重复传）。</param>
        [HttpPost("reconcile")]
        public async Task<ApiResponse<AcsReconcileResult>> Reconcile(
            [FromQuery] DateTimeOffset? from,
            [FromQuery] DateTimeOffset? to,
            [FromQuery] int? maxPages,
            [FromQuery] string[]? deviceId,
            CancellationToken cancellationToken)
        {
            EnsureStoreReady();

            if (!_reconcile.IsEnabled)
            {
                throw new DahuaApiException("事件对账已禁用（Dahua:EventReconcile:Enabled=false）", StatusCodes.Status503ServiceUnavailable, 503);
            }

            if (from.HasValue && to.HasValue && to.Value <= from.Value)
            {
                throw new DahuaApiException("结束时间必须大于开始时间", StatusCodes.Status400BadRequest);
            }

            var result = await _reconcile.RunOnceAsync(from, to, maxPages, deviceId, cancellationToken);

            return ApiResponse<AcsReconcileResult>.Ok(result);
        }

        /// <summary>事件类型字典（业务码 + 大华开门方式 / 操作码 / 进出方向 → 中文名）</summary>
        [HttpGet("type-dictionary")]
        public ApiResponse<object> TypeDictionary()
            => ApiResponse<object>.Ok(AcsEventTypeDictionary.Snapshot(), "事件类型字典");

        /// <summary>
        /// 手动重放 Spool 落盘事件（队列恢复后使用）：把落盘文件重新投进队列，
        /// 入库按去重键幂等，重复重放不会产生重复行。
        /// </summary>
        /// <param name="days">回看天数（默认 2）。</param>
        [HttpPost("replay-spool")]
        public async Task<ApiResponse<object>> ReplaySpool(
            [FromQuery] int? days,
            CancellationToken cancellationToken)
        {
            EnsureStoreReady();

            var replayed = await _spool.ReplayAsync(
                (envelope, token) => _publisher.PublishToQueueAsync(envelope, token),
                days ?? 2,
                cancellationToken);

            LogHelper.Info($"手动重放 Spool：{replayed} 条");

            return ApiResponse<object>.Ok(new { replayed }, $"已重放 {replayed} 条");
        }

        /// <summary>
        /// 取平台落盘的抓拍图（只接受纯文件名，防目录穿越）。
        /// 文件根目录为 <c>Settings:PicturePath</c>，按 <c>{设备}\{yyyyMMdd}\{文件名}</c> 递归查找。
        /// </summary>
        [HttpGet("pictures/{fileName}")]
        public IActionResult Picture(string fileName)
        {
            if (!IsSafeFileName(fileName))
            {
                return NotFound();
            }

            var root = _settings.PicturePath;
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                return NotFound();
            }

            string? match;
            try
            {
                match = Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories).FirstOrDefault();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "查找抓拍图失败：{FileName}", fileName);
                return NotFound();
            }

            if (match == null)
            {
                return NotFound();
            }

            // 二次校验：解析后的真实路径必须仍在配置的根目录内
            var fullPath = Path.GetFullPath(match);
            var rootPath = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("拒绝越界访问抓拍图：{FileName} → {Path}", fileName, fullPath);
                return NotFound();
            }

            return PhysicalFile(fullPath, ResolveContentType(fullPath));
        }

        private void EnsureStoreReady()
        {
            if (!_store.IsEnabled)
            {
                throw new DahuaApiException("事件库未启用（Dahua:EventStore:Enabled=false）", StatusCodes.Status503ServiceUnavailable, 503);
            }

            if (!_store.IsSchemaReady)
            {
                throw new DahuaApiException(
                    $"事件库未就绪：{_store.SchemaError ?? "表尚未创建"}",
                    StatusCodes.Status503ServiceUnavailable,
                    503);
            }
        }

        private static List<AcsManualEventRequest> ParseManualRequests(JsonElement body)
        {
            if (body.ValueKind == JsonValueKind.Array)
            {
                var list = new List<AcsManualEventRequest>();

                foreach (var item in body.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        throw new DahuaApiException("数组元素必须是对象", StatusCodes.Status400BadRequest);
                    }

                    list.Add(ParseManualRequest(item));
                }

                return list;
            }

            if (body.ValueKind == JsonValueKind.Object)
            {
                return new List<AcsManualEventRequest> { ParseManualRequest(body) };
            }

            throw new DahuaApiException("请求体必须是对象或对象数组", StatusCodes.Status400BadRequest);
        }

        private static AcsManualEventRequest ParseManualRequest(JsonElement element)
        {
            AcsManualEventRequest? request;

            try
            {
                request = element.Deserialize<AcsManualEventRequest>(ManualJsonOptions);
            }
            catch (JsonException ex)
            {
                throw new DahuaApiException($"请求体解析失败：{ex.Message}", StatusCodes.Status400BadRequest);
            }

            if (request == null)
            {
                throw new DahuaApiException("请求体解析失败", StatusCodes.Status400BadRequest);
            }

            if (string.IsNullOrWhiteSpace(request.DeviceId))
            {
                throw new DahuaApiException("设备标识 DeviceId 必填", StatusCodes.Status400BadRequest);
            }

            return request;
        }

        private static bool IsSafeFileName(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 200)
            {
                return false;
            }

            if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains(".."))
            {
                return false;
            }

            return fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static string ResolveContentType(string path)
            => Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".bmp" => "image/bmp",
                ".gif" => "image/gif",
                _ => "application/octet-stream",
            };
    }
}
