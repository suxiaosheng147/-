using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Platform;

namespace DahuaMachineDocking.WebApi.Services
{
    /// <summary>
    /// 宿主侧实现平台层的入队抽象：把平台同步命令落到真实的 <see cref="DeviceTaskQueue"/>（EF Core 持久化）。
    /// 这里只写入通用设备任务，不含任何平台专有回执信息。
    /// </summary>
    public sealed class PlatformTaskEnqueuer : IPlatformTaskEnqueuer
    {
        private readonly DeviceTaskQueue _tasks;
        private readonly IPlatformQueueMode _options;

        public PlatformTaskEnqueuer(DeviceTaskQueue tasks, IPlatformQueueMode options)
        {
            _tasks = tasks;
            _options = options;
        }

        public bool Enabled => _options.Enabled;

        public string NewBatchId() => Guid.NewGuid().ToString("N");

        public async Task<string?> TryEnqueueAsync(
            string deviceSn,
            DeviceTaskType taskType,
            object payload,
            string source,
            string description,
            string? taskId = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var task = await _tasks.EnqueueAsync(
                    taskType, deviceSn, payload, cancellationToken, source, description, taskId);
                return task.TaskId;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"设备 {deviceSn} 平台同步操作入队失败：{description}；{ex.Message}");
                return null;
            }
        }
    }
}
