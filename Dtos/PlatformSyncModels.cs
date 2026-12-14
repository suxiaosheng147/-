namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 队列模式下任务的回执通道：决定一批任务结束后用哪个平台接口、哪种报文回传结果。
    /// </summary>
    public enum PlatformSyncChannel
    {
        /// <summary>普通同步 · 人员：成功 id 列表 → <c>Settings:ReturnDataUrl</c>，失败列表 → <c>Settings:ReturnErrorUrl</c>。</summary>
        PersonNormal = 0,

        /// <summary>认证规则 · 人员：<c>List&lt;PutSyncPersonData&gt;</c> → <c>Settings:SyncPersonData</c>。</summary>
        PersonAuthRule,

        /// <summary>普通同步 · 门禁：<c>PutDoorUpdateData</c> → <c>Settings:DoorUpdateDataUrl</c>。</summary>
        DoorNormal,

        /// <summary>认证规则 · 门禁：<c>List&lt;PutSyncDoorData&gt;</c> → <c>Settings:SyncDoorData</c>。</summary>
        DoorAuthRule,

        /// <summary>普通同步 · 请假：成功 id（Guid）列表 → <c>Settings:UpdateLeave</c>。</summary>
        LeaveNormalSync,

        /// <summary>普通同步 · 请假恢复：成功 id（Guid）列表 → <c>Settings:UpdateReset</c>。</summary>
        LeaveNormalReset,

        /// <summary>认证规则 · 请假（同步与恢复共用）：<c>List&lt;PutSyncLeaveData&gt;</c> → <c>Settings:AuthRuleUpdateLeaveUrl</c>。</summary>
        LeaveAuthRule,
    }

    /// <summary>任务回执状态（落库为字符串）。</summary>
    public static class PlatformReceiptState
    {
        /// <summary>待回执：任务结束后由回执任务聚合并回传。</summary>
        public const string Pending = "Pending";

        /// <summary>已回执（成功发给平台）。</summary>
        public const string Sent = "Sent";

        /// <summary>回执失败（重试次数用尽）。</summary>
        public const string Failed = "Failed";
    }

    /// <summary>
    /// 回执元数据：入队时随任务落库，回执任务据此还原平台报文所需字段。
    /// </summary>
    public sealed class PlatformReceiptMeta
    {
        /// <summary>回执通道。</summary>
        public PlatformSyncChannel Channel { get; set; }

        /// <summary>普通同步：平台下发的数据 ID（人员 <c>PersonData.DataId</c>、门禁 <c>DoorData.dataId</c>）。</summary>
        public int? DataId { get; set; }

        /// <summary>认证规则：平台下发的数据 GUID（<c>SyncPersonDataPage.Id</c> / <c>AuthRuleDoorData.Id</c> / 请假 <c>Id</c>）。</summary>
        public Guid? PlatformId { get; set; }

        /// <summary>普通同步人员：回执接口的 DataType（学生 3 / 家长 4 / 职工 8）。</summary>
        public int ReturnDataType { get; set; }

        /// <summary>认证规则人员：源 ID 列表（平台原样回传）。</summary>
        public string? SourceIdList { get; set; }

        /// <summary>认证规则人员：源 ID 列表 1（平台原样回传）。</summary>
        public string? SourceIdList1 { get; set; }

        /// <summary>认证规则人员：人员类型（01 / 02 / 03）。</summary>
        public string? PersonType { get; set; }
    }

    /// <summary>队列模式 · 普通同步人员任务参数（增 / 改 / 删共用）。</summary>
    public sealed class PlatformPersonPayload
    {
        /// <summary>人员编号前缀（10 / 20 / 30）。</summary>
        public string Prefix { get; set; } = string.Empty;

        /// <summary>平台下发的人员数据（原样保存，执行时走与直发模式相同的逻辑）。</summary>
        public PersonData Person { get; set; } = new();

        /// <summary>操作方法（Add / Update / Delete）。</summary>
        public PersonMethod Method { get; set; }
    }

    /// <summary>队列模式 · 认证规则人员任务参数（增 / 改 / 删共用）。</summary>
    public sealed class PlatformAuthPersonPayload
    {
        /// <summary>平台下发的人员数据（认证规则口径，执行时走 <c>SyncAuthRuleInformation.AddPersonAsync</c> / DeletePerson）。</summary>
        public SyncPersonDataPage Person { get; set; } = new();
    }

    /// <summary>队列模式 · 门禁任务参数（普通同步与认证规则共用一套壳，用 <see cref="AuthRule"/> 区分）。</summary>
    public sealed class PlatformDoorPayload
    {
        /// <summary>是否认证规则口径（决定执行时走哪个静态方法）。</summary>
        public bool AuthRule { get; set; }

        /// <summary>普通同步门禁数据（<c>AuthRule=false</c> 时有效）。</summary>
        public DoorData? Door { get; set; }

        /// <summary>认证规则门禁数据（<c>AuthRule=true</c> 时有效）。</summary>
        public AuthRuleDoorData? AuthRuleDoor { get; set; }
    }

    /// <summary>队列模式 · 请假任务参数（同步 / 恢复共用）。</summary>
    public sealed class PlatformLeavePayload
    {
        /// <summary>是否认证规则口径。</summary>
        public bool AuthRule { get; set; }

        /// <summary>是否"请假恢复"（<c>false</c> = 设置请假）。</summary>
        public bool Reset { get; set; }

        /// <summary>设备侧用户 ID（<c>{type}{personId}-{machineSn}</c>）。</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>人员有效期数据（执行时直接交给 <c>SetPersonInfo.Set</c>）。</summary>
        public Person Person { get; set; } = new();
    }
}
