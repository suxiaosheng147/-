using DaHuaMachineDocking;

namespace DahuaMachineDocking.WebApi.Services.Platform
{
    /// <summary>人员同步批次（按类别流式产出，恢复"每类拉取→执行→回执"粒度）</summary>
    public sealed class PersonBatch
    {
        /// <summary>人员类型（01/02/03，认证规则批次取该批人员的类型）</summary>
        public string PersonType { get; init; } = string.Empty;

        /// <summary>本批人员命令</summary>
        public IReadOnlyList<PersonSyncCommand> Commands { get; init; } = [];
    }

    /// <summary>平台同步步骤（由适配器按平台语义编排顺序）</summary>
    public enum PlatformSyncStep
    {
        Person,
        Door,
        LeaveSync,
        LeaveReset,
        AcsEvent,
    }

    /// <summary>设备同步概览（平台无关）</summary>
    public sealed class PlatformSyncOverview
    {
        /// <summary>是否需要全量初始化</summary>
        public bool NeedInit { get; init; }

        /// <summary>待处理人员数量</summary>
        public int PersonCount { get; init; }

        /// <summary>待处理门禁数量</summary>
        public int DoorCount { get; init; }

        /// <summary>待同步请假数量</summary>
        public int LeaveSyncCount { get; init; }

        /// <summary>待恢复请假数量</summary>
        public int LeaveResetSyncCount { get; init; }

        /// <summary>本轮需要执行的步骤及顺序（适配器决定）</summary>
        public IReadOnlyList<PlatformSyncStep> Steps { get; init; } = [];

        /// <summary>适配器私有状态（核心层不解释，原样回传给同一适配器的 Pull 方法）</summary>
        public object? ProviderState { get; init; }
    }

    /// <summary>人员同步操作类型</summary>
    public enum PersonSyncOperation
    {
        Add,
        Update,
        Delete,
        Unknown,
    }

    /// <summary>人员同步命令（平台无关）</summary>
    public sealed class PersonSyncCommand
    {
        /// <summary>操作类型</summary>
        public PersonSyncOperation Operation { get; init; }

        /// <summary>平台原始操作方法值（超集：普通 1/2/3，认证 1/2/3 或其它无效值）</summary>
        public int RawMethod { get; init; }

        /// <summary>是否认证规则口径（设备权限布局与回执明细口径）</summary>
        public bool AuthRuleProfile { get; init; }

        /// <summary>平台侧数据键（普通同步为 DataId，认证规则为 Guid）</summary>
        public string PlatformKey { get; init; } = string.Empty;

        /// <summary>人员类型（01 学生 / 02 家长 / 03 职工）</summary>
        public string PersonType { get; init; } = string.Empty;

        /// <summary>平台人员 ID</summary>
        public int PersonId { get; init; }

        /// <summary>姓名</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>性别</summary>
        public bool Sex { get; init; }

        /// <summary>班级 ID</summary>
        public int ClassId { get; init; }

        /// <summary>人员编号</summary>
        public string? Code { get; init; }

        /// <summary>幼儿名称</summary>
        public string? ChildName { get; init; }

        /// <summary>关系</summary>
        public string? Relationship { get; init; }

        /// <summary>门编号（普通同步单门口径）</summary>
        public int Door { get; init; }

        /// <summary>门禁 Code（认证规则多门口径，逗号分隔）</summary>
        public string? DoorCode { get; init; }

        /// <summary>假日组</summary>
        public IReadOnlyList<int>? HolidayGroupCode { get; init; }

        /// <summary>假日计划编号（认证规则口径）</summary>
        public IReadOnlyList<int>? HolidayPeriodCode { get; init; }

        /// <summary>卡号</summary>
        public string? CardId { get; init; }

        /// <summary>旧卡号</summary>
        public string? OldCardId { get; init; }

        /// <summary>人脸照片地址</summary>
        public string? PhotoUrl { get; init; }

        /// <summary>是否更新人脸</summary>
        public bool UpdatePhoto { get; init; }

        /// <summary>源 ID 列表（平台回执原样回传）</summary>
        public string? SourceIdList { get; init; }

        /// <summary>源 ID 列表 1（平台回执原样回传）</summary>
        public string? SourceIdList1 { get; init; }
    }

    /// <summary>门禁/计划模板同步命令（平台无关）</summary>
    public sealed class DoorSyncCommand
    {
        /// <summary>是否认证规则口径</summary>
        public bool AuthRuleProfile { get; init; }

        /// <summary>操作类型（1 新增 / 2 修改 / 3 删除，其它视为不支持）</summary>
        public int Operation { get; init; }

        /// <summary>平台侧数据键（普通同步为 DataId，认证规则为 Guid）</summary>
        public string PlatformKey { get; init; } = string.Empty;

        /// <summary>门禁组号（普通 groupID / 认证规则 Code）</summary>
        public int GroupCode { get; init; }

        /// <summary>名称</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>周计划时间段</summary>
        public List<TimePeriod> TimePeriods { get; init; } = [];

        /// <summary>假日组数据</summary>
        public List<HolidayGroupData> HolidayGroupDatas { get; init; } = [];

        public string FromTime1 { get; init; } = string.Empty;
        public string ToTime1 { get; init; } = string.Empty;
        public string FromTime2 { get; init; } = string.Empty;
        public string ToTime2 { get; init; } = string.Empty;
        public string FromTime3 { get; init; } = string.Empty;
        public string ToTime3 { get; init; } = string.Empty;
        public string FromTime4 { get; init; } = string.Empty;
        public string ToTime4 { get; init; } = string.Empty;
    }

    /// <summary>请假/请假恢复同步命令（平台无关）</summary>
    public sealed class LeaveSyncCommand
    {
        /// <summary>是否认证规则口径</summary>
        public bool AuthRuleProfile { get; init; }

        /// <summary>是否请假恢复</summary>
        public bool Reset { get; init; }

        /// <summary>平台侧数据键（Guid 文本）</summary>
        public string PlatformKey { get; init; } = string.Empty;

        /// <summary>人员类型（01/02/03）</summary>
        public string PersonType { get; init; } = string.Empty;

        /// <summary>平台人员 ID</summary>
        public int PersonId { get; init; }

        /// <summary>人员名称</summary>
        public string PersonName { get; init; } = string.Empty;

        /// <summary>开始时间</summary>
        public string BeginTime { get; init; } = string.Empty;

        /// <summary>结束时间</summary>
        public string EndTime { get; init; } = string.Empty;

        /// <summary>计划模板号</summary>
        public string PlanTemplateNo { get; init; } = string.Empty;

        /// <summary>是否使能有效期</summary>
        public bool ValidEnable { get; init; } = true;

        /// <summary>假日组</summary>
        public List<int> HolidayGroupCode { get; init; } = [];
    }

    /// <summary>门禁事件补传请求（平台无关）</summary>
    public sealed class AcsEventQuery
    {
        /// <summary>平台请求 ID</summary>
        public Guid Id { get; init; }

        /// <summary>查询开始时间</summary>
        public DateTime StartTime { get; init; }

        /// <summary>查询结束时间</summary>
        public DateTime EndTime { get; init; }
    }

    /// <summary>人员下发单项明细结果</summary>
    public sealed class PersonDetailResult
    {
        /// <summary>是否成功</summary>
        public bool Success { get; set; }

        /// <summary>错误信息</summary>
        public string? ErrorMessage { get; set; }
    }

    /// <summary>认证规则人员三段下发明细（用于序列化进任务结果）</summary>
    public sealed class PersonSyncDetail
    {
        /// <summary>整体是否成功</summary>
        public bool Success { get; set; }

        /// <summary>人员信息结果</summary>
        public PersonDetailResult? InfoResult { get; set; }

        /// <summary>卡下发结果</summary>
        public PersonDetailResult? CardResult { get; set; }

        /// <summary>人脸下发结果</summary>
        public PersonDetailResult? FaceResult { get; set; }
    }

    /// <summary>人员下发错误项</summary>
    public sealed class PersonSyncIssue
    {
        /// <summary>错误说明</summary>
        public string? Message { get; set; }

        /// <summary>错误码</summary>
        public int ErrorCode { get; set; }
    }

    /// <summary>人员同步结果</summary>
    public sealed class PersonSyncResult
    {
        public string PlatformKey { get; init; } = string.Empty;
        public PersonSyncOperation Operation { get; init; }
        public int RawMethod { get; init; }
        public bool AuthRuleProfile { get; init; }
        public string PersonType { get; init; } = string.Empty;
        public bool Success { get; init; }
        public bool Retryable { get; init; }
        public string? ErrorMessage { get; init; }
        public IReadOnlyList<PersonSyncIssue> Issues { get; init; } = [];
        public PersonDetailResult? InfoResult { get; init; }
        public PersonDetailResult? CardResult { get; init; }
        public PersonDetailResult? FaceResult { get; init; }
        public string? SourceIdList { get; init; }
        public string? SourceIdList1 { get; init; }
    }

    /// <summary>门禁周计划下发明细（平台无关）</summary>
    public sealed class DoorOperationIssue
    {
        public bool Success { get; init; }
        public string RequestContent { get; init; } = string.Empty;
        public string PlainContent { get; init; } = string.Empty;
        public string ResponseContent { get; init; } = string.Empty;
        public string? ErrorMessage { get; init; }
    }

    /// <summary>假日计划下发明细（平台无关）</summary>
    public sealed class HolidayPlanOperationIssue
    {
        public string HolidayPlanNo { get; init; } = string.Empty;
        public bool Success { get; init; }
        public string RequestContent { get; init; } = string.Empty;
        public string ResponseContent { get; init; } = string.Empty;
        public string? ErrorMessage { get; init; }
    }

    /// <summary>假日组下发明细（平台无关）</summary>
    public sealed class HolidayGroupOperationIssue
    {
        public string HolidayGroupNo { get; init; } = string.Empty;
        public bool Success { get; init; }
        public string RequestContent { get; init; } = string.Empty;
        public string ResponseContent { get; init; } = string.Empty;
        public string? ErrorMessage { get; init; }
        public List<HolidayPlanOperationIssue> Plans { get; init; } = [];
    }

    /// <summary>门禁同步失败类型</summary>
    public enum DoorSyncFailureKind
    {
        None,
        DeviceFailure,
        InvalidOperation,
        EnqueueFailed,
        Exception,
    }

    /// <summary>门禁同步结果</summary>
    public sealed class DoorSyncResult
    {
        public string PlatformKey { get; init; } = string.Empty;
        public int Operation { get; init; }
        public bool AuthRuleProfile { get; init; }
        public bool Success { get; init; }
        public bool Retryable { get; init; }
        public DoorSyncFailureKind FailureKind { get; init; }
        public string? ErrorMessage { get; init; }
        public DoorOperationIssue? TimeDetail { get; init; }
        public IReadOnlyList<HolidayGroupOperationIssue>? HolidayDetails { get; init; }
    }

    /// <summary>请假同步结果</summary>
    public sealed class LeaveSyncResult
    {
        public string PlatformKey { get; init; } = string.Empty;
        public bool AuthRuleProfile { get; init; }
        public bool Success { get; init; }
        public bool Retryable { get; init; }
        public string? ErrorMessage { get; init; }
    }

    /// <summary>队列模式回执单条任务信息（由回执任务从任务表聚合）</summary>
    public sealed class PlatformReceiptItem
    {
        public bool Success { get; init; }
        public string? ErrorMessage { get; init; }
        public DateTime? FinishedAt { get; init; }
        public int? DataId { get; init; }
        public Guid? PlatformId { get; init; }
        public int ReturnDataType { get; init; }
        public string? PersonType { get; init; }
        public string? SourceIdList { get; init; }
        public string? SourceIdList1 { get; init; }
        public string? RawResultJson { get; init; }
        public PersonSyncDetail? PersonDetail { get; init; }
    }

    /// <summary>队列模式整批回执上下文（交给平台适配器还原并发送平台报文）</summary>
    public sealed class PlatformReceiptContext
    {
        public string ProviderId { get; init; } = string.Empty;
        public string Channel { get; init; } = string.Empty;
        public string MachineSn { get; init; } = string.Empty;
        public string BatchId { get; init; } = string.Empty;
        public IReadOnlyList<PlatformReceiptItem> Items { get; init; } = [];
    }

    /// <summary>队列模式平台同步任务载荷（平台无关命令 + 适配器标识）</summary>
    public sealed class PlatformSyncTaskPayload
    {
        /// <summary>平台适配器标识</summary>
        public string ProviderId { get; set; } = string.Empty;

        /// <summary>人员同步命令</summary>
        public PersonSyncCommand? Person { get; set; }

        /// <summary>门禁同步命令</summary>
        public DoorSyncCommand? Door { get; set; }

        /// <summary>请假同步命令</summary>
        public LeaveSyncCommand? Leave { get; set; }
    }
}
