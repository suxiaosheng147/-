using DahuaMachineDocking.WebApi.Dtos;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 门禁设备业务门面：统一走 <see cref="DeviceSession"/>（按设备串行 + 超时 + 错误归一），
    /// 内部仍调用既有 <c>Distribute</c> / <c>Customize</c> 实现——<b>设备报文与参数不变</b>。
    ///
    /// <para>
    /// 上层（任务执行器 / 控制器）只依赖本接口，不再直接拼 <c>loginID</c> 调 SDK。
    /// 旧调用方式仍然可用（过渡期），新代码统一走门面。
    /// </para>
    /// </summary>
    public interface IDeviceOperations
    {
        /// <summary>下发/更新人员基本信息。</summary>
        Task<DeviceResult<List<returnErrorModel>>> IssuePersonAsync(
            im_machine machine, string prefix, PersonData person, CancellationToken ct = default);

        /// <summary>删除人员（同时删除人脸）。</summary>
        Task<DeviceResult<List<returnErrorModel>>> DeletePersonAsync(
            im_machine machine, string prefix, PersonData person, CancellationToken ct = default);

        /// <summary>设置人员门权限。</summary>
        Task<DeviceResult> SetPersonPermissionAsync(
            im_machine machine, string prefix, PersonPermission permission, CancellationToken ct = default);

        /// <summary>下发卡。</summary>
        Task<DeviceResult> IssueCardAsync(
            im_machine machine, string cardId, string szUserId, CancellationToken ct = default);

        /// <summary>删除卡。</summary>
        Task<DeviceResult> DeleteCardAsync(
            im_machine machine, string cardId, CancellationToken ct = default);

        /// <summary>下发人脸（内部下载并压缩到 90KB 以内）。</summary>
        Task<DeviceResult> IssueFaceAsync(
            im_machine machine, string szUserId, string photoUrl, CancellationToken ct = default);

        /// <summary>删除人脸。</summary>
        Task<DeviceResult> DeleteFaceAsync(
            im_machine machine, string szUserId, CancellationToken ct = default);

        /// <summary>设置门禁时间段/计划。</summary>
        Task<DeviceResult> SetDoorTimeAsync(
            im_machine machine, DoorData data, CancellationToken ct = default);

        /// <summary>远程开门。</summary>
        Task<DeviceResult> OpenDoorAsync(
            im_machine machine, int doorNo, CancellationToken ct = default);

        /// <summary>远程关门。</summary>
        Task<DeviceResult> CloseDoorAsync(
            im_machine machine, int doorNo, CancellationToken ct = default);

        /// <summary>查询门状态（OPEN / CLOSE / BREAK / UNKNOWN）。</summary>
        Task<DeviceResult<string>> GetDoorStatusAsync(
            im_machine machine, int doorNo, CancellationToken ct = default);

        /// <summary>设置门禁运行状态（正常 / 常开 / 常闭）。</summary>
        Task<DeviceResult> SetDoorStateAsync(
            im_machine machine, int doorNo, DoorRunningState state, CancellationToken ct = default);

        /// <summary>设置周计划。</summary>
        Task<DeviceResult> SetWeekScheduleAsync(
            im_machine machine, SetWeekScheduleRequest request, CancellationToken ct = default);

        /// <summary>设置假日组 + 假日计划。</summary>
        Task<DeviceResult> SetHolidayAsync(
            im_machine machine, SetHolidayRequest request, CancellationToken ct = default);

        /// <summary>设备全量初始化。</summary>
        Task<DeviceResult> InitAsync(
            im_machine machine, CancellationToken ct = default);

        /// <summary>
        /// 读取设备当前墙钟（<c>QueryDeviceTime</c> 原始值，未做任何时区换算）。
        /// 口径判定用 <see cref="DeviceClock.Resolve"/>。
        /// </summary>
        Task<DeviceResult<DateTime>> GetDeviceClockAsync(
            im_machine machine, CancellationToken ct = default);

        /// <summary>
        /// 写入设备墙钟（<c>SetupDeviceTime</c>）。参数是<b>设备侧墙钟</b>，
        /// 不是平台本地时间——换算见 <see cref="DeviceClock.TargetClock"/>。
        /// </summary>
        Task<DeviceResult> SetDeviceClockAsync(
            im_machine machine, DateTime deviceClock, CancellationToken ct = default);

        #region 队列模式（平台同步）专用

        /// <summary>
        /// 队列模式 · 普通同步人员：增 / 改 / 删走与直发模式完全相同的实现
        /// （<c>SyncInformation.AddPerson</c> / <c>UpdatePerson</c> / <c>DeletePerson</c>）。
        /// </summary>
        Task<DeviceResult> SyncPlatformPersonAsync(
            im_machine machine, string prefix, PersonData person, PersonMethod method, CancellationToken ct = default);

        /// <summary>
        /// 队列模式 · 认证规则人员：走 <c>SyncAuthRuleInformation.AddPersonAsync</c>，
        /// 返回结构化结果（回执报文需要人员/卡/人脸三段明细）。
        /// </summary>
        Task<DeviceResult<OperationMachineResult>> SyncPlatformAuthPersonAsync(
            im_machine machine, SyncPersonDataPage person, CancellationToken ct = default);

        /// <summary>队列模式 · 认证规则人员删除（走 <c>SyncAuthRuleInformation.DeletePerson</c>）。</summary>
        Task<DeviceResult> SyncPlatformAuthPersonDeleteAsync(
            im_machine machine, SyncPersonDataPage person, CancellationToken ct = default);

        /// <summary>队列模式 · 普通同步门禁（<paramref name="delete"/> 区分删除与新增/更新）。</summary>
        Task<DeviceResult> SyncPlatformDoorAsync(
            im_machine machine, DoorData door, bool delete, CancellationToken ct = default);

        /// <summary>队列模式 · 认证规则门禁（<paramref name="delete"/> 区分删除与新增/更新）。</summary>
        Task<DeviceResult> SyncPlatformAuthDoorAsync(
            im_machine machine, AuthRuleDoorData door, bool delete, CancellationToken ct = default);

        /// <summary>队列模式 · 请假（设置 / 恢复都是写人员有效期）。</summary>
        Task<DeviceResult> SyncPlatformLeaveAsync(
            im_machine machine, Person person, string userId, CancellationToken ct = default);

        #endregion

        #region 查询 / 读取操作

        /// <summary>读取门禁配置（门数量、名称等）。</summary>
        Task<DeviceResult<bool>> GetDoorConfigAsync(
            im_machine machine, CancellationToken ct = default);

        /// <summary>读取周计划模板。</summary>
        Task<DeviceResult<WeekScheduleModel>> GetWeekScheduleAsync(
            im_machine machine, int index, CancellationToken ct = default);

        /// <summary>读取假日组 + 假日计划。</summary>
        Task<DeviceResult<HolidayConfigModel>> GetHolidayAsync(
            im_machine machine, int groupIndex, int planIndex, CancellationToken ct = default);

        /// <summary>查询单个人员详情。</summary>
        Task<DeviceResult<PersonInfoModel>> QueryPersonAsync(
            im_machine machine, string szUserId, string personType, int personId, CancellationToken ct = default);

        /// <summary>查询人员列表（分页）。</summary>
        Task<DeviceResult<PersonListResult>> QueryPersonPageAsync(
            im_machine machine, QueryPersonListRequest request, CancellationToken ct = default);

        /// <summary>查询单张卡。</summary>
        Task<DeviceResult<CardInfoModel>> QueryCardAsync(
            im_machine machine, string platformCardNo, CancellationToken ct = default);

        /// <summary>查询卡列表。</summary>
        Task<DeviceResult<List<CardInfoModel>>> QueryCardListAsync(
            im_machine machine, int take, CancellationToken ct = default);

        /// <summary>查询人脸是否存在。</summary>
        Task<DeviceResult<FaceInfoModel>> QueryFaceAsync(
            im_machine machine, string szUserId, CancellationToken ct = default);

        /// <summary>下载人脸照片。</summary>
        Task<DeviceResult<FacePhotoModel>> QueryFacePhotoAsync(
            im_machine machine, string szUserId, string personType, int personId, CancellationToken ct = default);

        /// <summary>查询门禁考勤记录（Events 口径，含抓拍图落盘）。</summary>
        Task<DeviceResult<List<Events>>> QueryDoorRecordsAsync(
            im_machine machine, DateTime startTime, DateTime endTime, CancellationToken ct = default);

        /// <summary>查询门禁记录（原始结构口径，含 Raw 字段，对账用）。</summary>
        Task<DeviceResult<List<DoorRecordItem>>> QueryDoorRecordsRawAsync(
            im_machine machine, DateTime startTime, DateTime endTime, CancellationToken ct = default);

        /// <summary>查询报警记录（对账用）。</summary>
        Task<DeviceResult<List<AlarmRecordInfo>>> QueryAlarmRecordsAsync(
            im_machine machine, DateTime startTime, DateTime endTime, CancellationToken ct = default);

        /// <summary>
        /// 设备探活（主动查询设备时间，开销最小的 SDK 调用之一）。
        /// 不受会话降级短路影响，由调用方（看门狗）根据结果决定是否恢复/降级。
        /// </summary>
        Task<DeviceResult> ProbeAsync(im_machine machine, CancellationToken ct = default);

        #endregion

        #region 带明细的门禁写操作（认证规则同步专用）

        /// <summary>设置门禁时间段，回传结构化明细（认证规则回执需要）。</summary>
        Task<DeviceResult<DoorIssueDetail>> SetDoorTimeWithDetailAsync(
            im_machine machine, DoorData data, CancellationToken ct = default);

        /// <summary>下发假日组 + 假日计划，回传结构化明细（认证规则回执需要）。</summary>
        Task<DeviceResult<List<HolidayIssueDetail>>> SetDoorHolidayWithDetailAsync(
            im_machine machine, List<HolidayGroupData> groups, int doorNo, CancellationToken ct = default);

        #endregion
    }
}
