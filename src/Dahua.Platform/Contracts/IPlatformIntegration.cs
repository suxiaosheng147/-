namespace DahuaMachineDocking.WebApi.Services.Platform
{
    /// <summary>
    /// 统一第三方平台对接契约：每个平台提供一个实现（如 KrSetting）。
    ///
    /// <para>
    /// 核心同步编排只依赖本契约与设备门面 <c>IDeviceOperations</c>，
    /// 不感知任何具体平台的 URL、鉴权方式、报文模型与同步模式差异。
    /// </para>
    /// </summary>
    public interface IPlatformIntegration
    {
        /// <summary>平台标识（配置 Platform:Provider 对应的值，如 KrSetting）</summary>
        string ProviderId { get; }

        /// <summary>是否已配置远程服务配置上报地址（未配置时调度跳过整轮）</summary>
        bool HasRemoteServiceConfigUrl { get; }

        /// <summary>拉取设备同步概览（是否需要初始化、各类别待处理数量及步骤顺序）</summary>
        Task<PlatformSyncOverview> GetOverviewAsync(string machineSn, CancellationToken ct);

        /// <summary>
        /// 流式拉取待同步人员变更：平台按类别产出批次（普通同步 01/02/03 三批，认证规则单批），
        /// 编排器每拉一批即执行+回执+Delay，恢复"按类别交错"的原行为
        /// </summary>
        IAsyncEnumerable<PersonBatch> PullPersonChangesAsync(
            string machineSn, PlatformSyncOverview overview, CancellationToken ct = default);

        /// <summary>拉取待同步门禁/计划模板变更</summary>
        Task<IReadOnlyList<DoorSyncCommand>> PullDoorChangesAsync(
            string machineSn, PlatformSyncOverview overview, CancellationToken ct);

        /// <summary>拉取待同步请假/请假恢复变更</summary>
        Task<IReadOnlyList<LeaveSyncCommand>> PullLeaveChangesAsync(
            string machineSn, bool reset, PlatformSyncOverview overview, CancellationToken ct);

        /// <summary>拉取门禁事件补传请求；无请求时返回 null</summary>
        Task<AcsEventQuery?> PullAcsEventQueryAsync(string machineSn, CancellationToken ct);

        /// <summary>上报初始化完成</summary>
        Task ReportInitAsync(string machineSn, CancellationToken ct);

        /// <summary>上报人员同步结果</summary>
        Task ReportPersonsAsync(string machineSn, IReadOnlyList<PersonSyncResult> results, CancellationToken ct);

        /// <summary>上报门禁同步结果</summary>
        Task ReportDoorsAsync(string machineSn, IReadOnlyList<DoorSyncResult> results, CancellationToken ct);

        /// <summary>上报请假同步结果（reset 区分请假/请假恢复）</summary>
        Task ReportLeavesAsync(string machineSn, bool reset, IReadOnlyList<LeaveSyncResult> results, CancellationToken ct);

        /// <summary>上报门禁事件记录（dataJson 为设备记录序列化结果）</summary>
        Task ReportAcsEventAsync(
            string machineSn, AcsEventQuery query, string dataJson, bool hasRecords, CancellationToken ct);

        /// <summary>队列模式：整批任务结束后按通道回传平台</summary>
        Task SendReceiptAsync(PlatformReceiptContext context, CancellationToken ct);

        /// <summary>上报「设备 → 远程主机」绑定配置</summary>
        Task PushRemoteServiceConfigAsync(string machineSn, CancellationToken ct);
    }
}
