using DahuaMachineDocking.Platform.Contracts;
using DahuaMachineDocking.Repository.Repositories;

namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KR 回执库运维适配：把平台通用运维契约（启动建表 / 人工重发失败回执）落到 KR 回执仓储。
    /// </summary>
    public sealed class KrPlatformReceiptMaintenance : IPlatformStorageInitializer, IPlatformReceiptAdmin
    {
        private readonly IKrPlatformReceiptRepository _receipts;

        public KrPlatformReceiptMaintenance(IKrPlatformReceiptRepository receipts)
        {
            _receipts = receipts;
        }

        /// <inheritdoc />
        public Task EnsureSchemaAsync(CancellationToken ct = default)
            => _receipts.EnsureSchemaAsync(ct);

        /// <inheritdoc />
        public Task<int> ResetFailedAsync(int take = 500, CancellationToken ct = default)
            => _receipts.ResetFailedAsync(take, ct);
    }
}
