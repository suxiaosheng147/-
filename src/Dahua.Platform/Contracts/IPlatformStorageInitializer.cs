namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>平台专属存储的启动建表入口（各平台按需实现，宿主启动时统一调用）。</summary>
    public interface IPlatformStorageInitializer
    {
        /// <summary>建表 / 补列（幂等）。</summary>
        Task EnsureSchemaAsync(CancellationToken ct = default);
    }
}
