using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Platform;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 宿主侧实现平台层的入队抽象：把平台同步命令落到真实的 <see cref="DeviceTaskQueue"/>（EF Core 持久化）。
    /// 平台项目因此无需引用宿主的任务队列与数据层。
    /// </summary>
    public sealed class PlatformTaskEnqueuer : IPlatformTaskEnqueuer
    {
        private readonly DeviceTaskQueue _tasks;
        private readonly KrSettingQueueModeOptions _options;

        public PlatformTaskEnqueuer(DeviceTaskQueue tasks, KrSettingQueueModeOptions options)
        {
            _tasks = tasks;
            _options = options;
        }

        public bool Enabled => _options.Enabled;

        public string NewBatchId() => Guid.NewGuid().ToString("N");

        public async Task<bool> TryEnqueueAsync(
            string deviceSn,
            DeviceTaskType taskType,
            object payload,
            string source,
            string description,
            PlatformReceiptMeta receipt,
            string batchId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await _tasks.EnqueueAsync(
                    taskType, deviceSn, payload, cancellationToken, source, description, receipt, batchId);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"设备 {deviceSn} 平台同步操作入队失败：{description}；{ex.Message}");
                return false;
            }
        }
    }
}
