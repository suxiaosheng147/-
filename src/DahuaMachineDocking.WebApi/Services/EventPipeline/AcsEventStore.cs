using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Repositories;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 门禁事件库业务门面（Sqlite / MySql / SqlServer）。
    ///
    /// <para>
    /// 幂等：写入按 <see cref="AcsEventRecord.DedupHash"/> 唯一索引去重，
    /// 同一条事件被"实时回调 + 历史对账 + 手工补录"各收到一次也只落一行。
    /// </para>
    /// <para>
    /// 数据存取委托 <see cref="IAcsEventRepository"/>；本类负责幂等判定、报文落库策略与运行统计。
    /// </para>
    /// </summary>
    public sealed class AcsEventStore
    {
        private readonly IAcsEventRepository _repository;
        private readonly AcsEventStoreOptions _options;
        private readonly ILogger<AcsEventStore> _logger;

        /// <summary>统计里的时间按配置时区还原（与库里读出的时间显示一致）。</summary>
        private readonly TimeSpan _displayOffset;

        private readonly object _statisticsLock = new();

        private int _schemaReady;
        private long _inserted;
        private long _duplicates;
        private long _failed;
        private DateTimeOffset? _lastStoredAt;
        private string? _lastError;
        private DateTimeOffset? _lastErrorAt;

        public AcsEventStore(
            IAcsEventRepository repository,
            AcsEventStoreOptions options,
            IOptions<DahuaTimeOptions> timeOptions,
            ILogger<AcsEventStore> logger)
        {
            _repository = repository;
            _options = options;
            _logger = logger;
            _displayOffset = timeOptions.Value.ResolveOffset();
        }

        /// <summary>是否启用落库。</summary>
        public bool IsEnabled => _options.Enabled;

        /// <summary>数据库类型名（Sqlite / MySql / SqlServer）。</summary>
        public string ProviderName => _options.ResolveProvider().ToString();

        /// <summary>表名。</summary>
        public string TableName => string.IsNullOrWhiteSpace(_options.TableName) ? "AcsEvents" : _options.TableName.Trim();

        /// <summary>表结构是否已就绪。</summary>
        public bool IsSchemaReady => Volatile.Read(ref _schemaReady) == 1;

        /// <summary>表结构错误（未就绪时给出原因）。</summary>
        public string? SchemaError { get; private set; }

        /// <summary>建库建表；<c>AutoCreate=false</c> 时只做一次连通性与表存在性检查。</summary>
        public async Task<bool> EnsureCreatedAsync(CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                SchemaError = "事件库未启用（Dahua:EventStore:Enabled=false）";
                return false;
            }

            try
            {
                await _repository.EnsureSchemaAsync(ct);

                Interlocked.Exchange(ref _schemaReady, 1);
                SchemaError = null;
                LogHelper.Info($"事件存储已就绪：{ProviderName} / {TableName}");
                return true;
            }
            catch (Exception ex)
            {
                SchemaError = ex.Message;
                Interlocked.Exchange(ref _schemaReady, 0);
                _logger.LogError(ex, "事件库初始化失败：{Provider}", ProviderName);
                LogHelper.Error($"事件库初始化失败（{ProviderName}）：", ex);
                return false;
            }
        }

        /// <summary>
        /// 批量写入（按去重键幂等）。
        /// 返回本次<b>真正新增</b>的去重键集合，供上层判断是否需要转发。
        /// </summary>
        public async Task<AcsEventWriteResult> AddBatchAsync(
            IReadOnlyList<AcsEventRecord> records,
            CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                // 事件库未启用时不阻断消费（不重试、不进死信），仅记录原因
                return new AcsEventWriteResult(0, records.Count, true, "事件库未启用");
            }

            if (records.Count == 0)
            {
                return new AcsEventWriteResult(0, 0, true, null, new HashSet<string>());
            }

            try
            {
                var hashes = records
                    .Select(r => r.DedupHash)
                    .Where(h => !string.IsNullOrEmpty(h))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                var existingSet = await _repository.GetExistingDedupHashesAsync(hashes, ct);
                var insertedKeys = new HashSet<string>(StringComparer.Ordinal);
                var now = DateTimeOffset.UtcNow;
                int skipped = 0;
                var toInsert = new List<AcsEventRecord>(records.Count);

                foreach (var record in records)
                {
                    if (string.IsNullOrEmpty(record.DedupHash) ||
                        existingSet.Contains(record.DedupHash) ||
                        !insertedKeys.Add(record.DedupKey))
                    {
                        skipped++;
                        continue;
                    }

                    // 报文落库策略在此统一生效（回调 / 对账 / 手工补录三条通道都经过这里）
                    ApplyPayloadPolicy(record);

                    record.StoredAt = now;
                    toInsert.Add(record);
                }

                if (toInsert.Count > 0)
                {
                    await _repository.InsertBatchAsync(toInsert, ct);
                }

                Interlocked.Add(ref _inserted, insertedKeys.Count);
                Interlocked.Add(ref _duplicates, skipped);

                if (insertedKeys.Count > 0)
                {
                    lock (_statisticsLock)
                    {
                        _lastStoredAt = now;
                    }
                }

                return new AcsEventWriteResult(insertedKeys.Count, skipped, true, null, insertedKeys);
            }
            catch (Exception ex)
            {
                Interlocked.Add(ref _failed, records.Count);
                RecordError(ex);

                _logger.LogError(ex, "事件入库失败，{Count} 条", records.Count);
                LogHelper.Error("事件入库失败：", ex);

                return new AcsEventWriteResult(0, records.Count, false, ex.Message);
            }
        }

        /// <summary>按条件查询（返回当前页与总数）。</summary>
        public Task<(IReadOnlyList<AcsEventRecord> Items, long Total)> QueryAsync(
            Repository.Models.AcsEventQuery query,
            CancellationToken ct = default)
            => _repository.QueryAsync(query, ct);

        /// <summary>按主键查询单条事件。</summary>
        public Task<AcsEventRecord?> GetByIdAsync(long id, CancellationToken ct = default)
            => _repository.GetByIdAsync(id, ct);

        /// <summary>维度分布（设备 / 来源 / 通道 / 开门方式 / 进出 / 失败操作码）</summary>
        public Task<AcsEventFacets> GetFacetsAsync(int limit = 50, CancellationToken ct = default)
            => _repository.GetFacetsAsync(limit, ct);

        /// <summary>事件库统计。</summary>
        public async Task<AcsEventStoreStatistics> GetStatisticsAsync(CancellationToken ct = default)
        {
            long? totalRows = null;
            string? queryError = null;

            if (IsEnabled && IsSchemaReady)
            {
                try
                {
                    totalRows = await _repository.CountAsync(ct);
                }
                catch (Exception ex)
                {
                    queryError = ex.Message;
                }
            }

            lock (_statisticsLock)
            {
                return new AcsEventStoreStatistics
                {
                    Enabled = IsEnabled,
                    Provider = ProviderName,
                    TableName = TableName,
                    SchemaReady = IsSchemaReady,
                    SchemaError = SchemaError,
                    Inserted = Interlocked.Read(ref _inserted),
                    Duplicates = Interlocked.Read(ref _duplicates),
                    Failed = Interlocked.Read(ref _failed),
                    TotalRows = totalRows,
                    LastStoredAt = _lastStoredAt?.ToOffset(_displayOffset),
                    LastError = queryError ?? _lastError,
                    LastErrorAt = _lastErrorAt?.ToOffset(_displayOffset),
                };
            }
        }

        /// <summary>删除早于阈值的记录，返回删除条数。</summary>
        public Task<int> DeleteOlderThanAsync(DateTimeOffset threshold, CancellationToken ct = default)
            => _repository.DeleteOlderThanAsync(threshold, ct);

        /// <summary>计算去重哈希（SHA-256，十六进制小写）。</summary>
        public static string ComputeDedupHash(string dedupKey)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(dedupKey ?? string.Empty));

            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        /// <summary>
        /// 报文落库策略：<c>EventStore:StorePayload=false</c> 时不落报文；
        /// 超过 <c>EventStore:MaxPayloadBytes</c> 时按字符截断并标记 <see cref="AcsEventRecord.PayloadTruncated"/>。
        /// </summary>
        private void ApplyPayloadPolicy(AcsEventRecord record)
        {
            if (!_options.StorePayload)
            {
                record.Payload = null;
                record.PayloadBytes = 0;
                record.PayloadTruncated = false;
                return;
            }

            if (string.IsNullOrEmpty(record.Payload))
            {
                record.PayloadBytes = 0;
                record.PayloadTruncated = false;
                return;
            }

            var maxBytes = Math.Max(_options.MaxPayloadBytes, 1024);
            var bytes = Encoding.UTF8.GetByteCount(record.Payload);

            if (bytes <= maxBytes)
            {
                record.PayloadBytes = bytes;
                record.PayloadTruncated = false;
                return;
            }

            // 按字符比例截断，避免切断代理对
            var keep = Math.Max(1, record.Payload.Length * maxBytes / bytes);

            record.Payload = record.Payload[..Math.Min(keep, record.Payload.Length)];
            record.PayloadBytes = Encoding.UTF8.GetByteCount(record.Payload);
            record.PayloadTruncated = true;
        }

        private void RecordError(Exception ex)
        {
            lock (_statisticsLock)
            {
                _lastError = ex.Message;
                _lastErrorAt = DateTimeOffset.UtcNow;
            }
        }
    }
}
