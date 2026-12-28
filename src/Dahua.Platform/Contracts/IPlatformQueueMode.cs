namespace DahuaMachineDocking.Platform.Contracts
{
    /// <summary>平台队列模式开关（宿主的通用入队实现只关心是否启用）。</summary>
    public interface IPlatformQueueMode
    {
        /// <summary>队列模式是否启用。</summary>
        bool Enabled { get; }
    }
}
