using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Repositories;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 平台同步入队：把同步命令转成通用设备任务，并在 KR 专属回执库登记回执元数据。
    /// <para>
    /// 先按命令指纹在 KR 回执库占位（唯一索引挡住"未回执就重复下发"），再入队通用任务并回填 <c>TaskId</c>；
    /// 入队失败会删除占位，让平台下一轮可重新下发。通用任务与 KR 回执分属两个库，因此不是单事务。
    /// </para>
    /// </summary>
    public sealed class KrPlatformTaskEnqueuer
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IPlatformTaskEnqueuer _host;
        private readonly IKrPlatformReceiptRepository _receipts;
        private readonly KrSettingQueueModeOptions _options;
        private readonly IPlatformIntegration _platform;
        private readonly ILogger<KrPlatformTaskEnqueuer> _logger;

        public KrPlatformTaskEnqueuer(
            IPlatformTaskEnqueuer host,
            IKrPlatformReceiptRepository receipts,
            KrSettingQueueModeOptions options,
            IPlatformIntegration platform,
            ILogger<KrPlatformTaskEnqueuer> logger)
        {
            _host = host;
            _receipts = receipts;
            _options = options;
            _platform = platform;
            _logger = logger;
        }

        public bool Enabled => _options.Enabled;

        public string NewBatchId() => _host.NewBatchId();

        /// <summary>入队通用任务并登记 KR 回执；同指纹在途时跳过并返回 <c>true</c>（视为已受理）。</summary>
        public async Task<bool> TryEnqueueAsync(
            string deviceSn,
            DeviceTaskType taskType,
            object payload,
            string source,
            string description,
            KrReceiptMeta receipt,
            string batchId,
            string? dedupKey = null,
            CancellationToken cancellationToken = default)
        {
            if (!Enabled)
            {
                return false;
            }

            string receiptId = Guid.NewGuid().ToString("D");
            string taskId = Guid.NewGuid().ToString("D");

            // ① 先占位：唯一索引挡住同指纹在途命令，避免重复入队与重复下发
            bool inserted;
            try
            {
                inserted = await _receipts.TryInsertPendingAsync(new KrPlatformReceipt
                {
                    Id = receiptId,
                    TaskId = taskId,
                    BatchId = batchId,
                    ProviderId = receipt.ProviderId ?? _platform.ProviderId,
                    Channel = receipt.Channel.ToString(),
                    State = KrReceiptState.Pending,
                    DedupKey = dedupKey,
                    MetaJson = JsonSerializer.Serialize(receipt, JsonOptions),
                    CreatedAt = DateTime.Now,
                }, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "设备 {DeviceSn} KR 回执占位失败（批次 {BatchId}）", deviceSn, batchId);
                return false;
            }

            if (!inserted)
            {
                _logger.LogInformation("平台命令去重跳过：设备 {DeviceSn} {Description}（同命令在途未回执）", deviceSn, description);
                return true;
            }

            // ② 入队通用任务（复用占位时的 taskId），失败则删除占位释放指纹
            try
            {
                string? actualTaskId = await _host.TryEnqueueAsync(
                    deviceSn, taskType, payload, source, description,
                    taskId: taskId, cancellationToken: cancellationToken);

                if (string.IsNullOrWhiteSpace(actualTaskId))
                {
                    await _receipts.DeleteAsync(receiptId, cancellationToken);
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "任务 {TaskId} 入队失败，回滚 KR 回执占位", taskId);
                try
                {
                    await _receipts.DeleteAsync(receiptId, cancellationToken);
                }
                catch (Exception cleanupEx)
                {
                    _logger.LogWarning(cleanupEx, "任务 {TaskId} KR 回执占位回滚失败", taskId);
                }

                return false;
            }
        }
    }
}
