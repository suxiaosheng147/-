namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>平台回执运维入口（宿主控制器通过抽象调用，不依赖具体平台仓储）。</summary>
    public interface IPlatformReceiptAdmin
    {
        /// <summary>把回执失败的登记重置为待回执，返回重置条数。</summary>
        Task<int> ResetFailedAsync(int take = 500, CancellationToken ct = default);
    }
}
