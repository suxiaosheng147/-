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
        /// <summary>下发/更新人员基本信息（设备用户 ID 由调用方按平台规则拼装）</summary>
        Task<DeviceResult<List<returnErrorModel>>> IssuePersonAsync(
            DeviceConnection machine, string szUserId, PersonData person, CancellationToken ct = default);

        /// <summary>删除人员（同时删除人脸）。设备用户 ID 由调用方按平台规则拼装。</summary>
        Task<DeviceResult<List<returnErrorModel>>> DeletePersonAsync(
            DeviceConnection machine, string szUserId, PersonData person, CancellationToken ct = default);

        /// <summary>设置人员门权限。设备用户 ID 由调用方按平台规则拼装。</summary>
        Task<DeviceResult> SetPersonPermissionAsync(
            DeviceConnection machine, string szUserId, PersonPermission permission, CancellationToken ct = default);

        /// <summary>下发卡。</summary>
        Task<DeviceResult> IssueCardAsync(
            DeviceConnection machine, string cardId, string szUserId, CancellationToken ct = default);

        /// <summary>删除卡。</summary>
        Task<DeviceResult> DeleteCardAsync(
            DeviceConnection machine, string cardId, CancellationToken ct = default);

        /// <summary>下发人脸（内部下载并压缩到 90KB 以内）。</summary>
        Task<DeviceResult> IssueFaceAsync(
            DeviceConnection machine, string szUserId, string photoUrl, CancellationToken ct = default);

        /// <summary>删除人脸。</summary>
        Task<DeviceResult> DeleteFaceAsync(
            DeviceConnection machine, string szUserId, CancellationToken ct = default);

        /// <summary>设置门禁时间段/计划。</summary>
        Task<DeviceResult> SetDoorTimeAsync(
            DeviceConnection machine, DoorData data, CancellationToken ct = default);

        /// <summary>远程开门。</summary>
        Task<DeviceResult> OpenDoorAsync(
            DeviceConnection machine, int doorNo, CancellationToken ct = default);

        /// <summary>远程关门。</summary>
        Task<DeviceResult> CloseDoorAsync(
            DeviceConnection machine, int doorNo, CancellationToken ct = default);

        /// <summary>查询门状态（OPEN / CLOSE / BREAK / UNKNOWN）。</summary>
        Task<DeviceResult<string>> GetDoorStatusAsync(
            DeviceConnection machine, int doorNo, CancellationToken ct = default);

        /// <summary>设置门禁运行状态（正常 / 常开 / 常闭）。</summary>
        Task<DeviceResult> SetDoorStateAsync(
            DeviceConnection machine, int doorNo, DoorRunningState state, CancellationToken ct = default);

        /// <summary>设置周计划。</summary>
        Task<DeviceResult> SetWeekScheduleAsync(
            DeviceConnection machine, SetWeekScheduleRequest request, CancellationToken ct = default);

        /// <summary>设置假日组 + 假日计划。</summary>
        Task<DeviceResult> SetHolidayAsync(
            DeviceConnection machine, SetHolidayRequest request, CancellationToken ct = default);

        /// <summary>设备全量初始化。</summary>
        Task<DeviceResult> InitAsync(
            DeviceConnection machine, CancellationToken ct = default);

        /// <summary>
        /// 读取设备当前墙钟（<c>QueryDeviceTime</c> 原始值，未做任何时区换算）。
        /// 口径判定用 <see cref="DeviceClock.Resolve"/>。
        /// </summary>
        Task<DeviceResult<DateTime>> GetDeviceClockAsync(
            DeviceConnection machine, CancellationToken ct = default);

        /// <summary>
        /// 写入设备墙钟（<c>SetupDeviceTime</c>）。参数是<b>设备侧墙钟</b>，
        /// 不是平台本地时间——换算见 <see cref="DeviceClock.TargetClock"/>。
        /// </summary>
        Task<DeviceResult> SetDeviceClockAsync(
            DeviceConnection machine, DateTime deviceClock, CancellationToken ct = default);

        #region 组合下发 / 有效期 / 结构化明细（通用设备能力）

        /// <summary>人员组合下发（信息 + 可选卡 + 可选人脸），返回三段明细</summary>
        Task<DeviceResult<DevicePersonApplyDetail>> ApplyPersonAsync(
            DeviceConnection machine, DevicePersonApplyInput input, CancellationToken ct = default);

        /// <summary>写人员有效期（起止时间 + 是否启用）</summary>
        Task<DeviceResult> SetPersonValidityAsync(
            DeviceConnection machine, Person person, string userId, CancellationToken ct = default);

        #endregion

        #region 查询 / 读取操作

        /// <summary>读取门禁配置（门数量、名称等）。</summary>
        Task<DeviceResult<bool>> GetDoorConfigAsync(
            DeviceConnection machine, CancellationToken ct = default);

        /// <summary>读取周计划模板。</summary>
        Task<DeviceResult<WeekScheduleModel>> GetWeekScheduleAsync(
            DeviceConnection machine, int index, CancellationToken ct = default);

        /// <summary>读取假日组 + 假日计划。</summary>
        Task<DeviceResult<HolidayConfigModel>> GetHolidayAsync(
            DeviceConnection machine, int groupIndex, int planIndex, CancellationToken ct = default);

        /// <summary>查询单个人员详情。</summary>
        Task<DeviceResult<PersonInfoModel>> QueryPersonAsync(
            DeviceConnection machine, string szUserId, string personType, int personId, CancellationToken ct = default);

        /// <summary>查询人员列表（分页）。</summary>
        Task<DeviceResult<PersonListResult>> QueryPersonPageAsync(
            DeviceConnection machine, QueryPersonListRequest request, CancellationToken ct = default);

        /// <summary>查询单张卡。</summary>
        Task<DeviceResult<CardInfoModel>> QueryCardAsync(
            DeviceConnection machine, string platformCardNo, CancellationToken ct = default);

        /// <summary>查询卡列表。</summary>
        Task<DeviceResult<List<CardInfoModel>>> QueryCardListAsync(
            DeviceConnection machine, int take, CancellationToken ct = default);

        /// <summary>查询人脸是否存在。</summary>
        Task<DeviceResult<FaceInfoModel>> QueryFaceAsync(
            DeviceConnection machine, string szUserId, CancellationToken ct = default);

        /// <summary>下载人脸照片。</summary>
        Task<DeviceResult<FacePhotoModel>> QueryFacePhotoAsync(
            DeviceConnection machine, string szUserId, string personType, int personId, CancellationToken ct = default);

        /// <summary>查询门禁考勤记录（Events 口径，含抓拍图落盘）。</summary>
        Task<DeviceResult<List<Events>>> QueryDoorRecordsAsync(
            DeviceConnection machine, DateTime startTime, DateTime endTime, CancellationToken ct = default);

        /// <summary>查询门禁记录（原始结构口径，含 Raw 字段，对账用）。</summary>
        Task<DeviceResult<List<DoorRecordItem>>> QueryDoorRecordsRawAsync(
            DeviceConnection machine, DateTime startTime, DateTime endTime, CancellationToken ct = default);

        /// <summary>查询报警记录（对账用）。</summary>
        Task<DeviceResult<List<AlarmRecordInfo>>> QueryAlarmRecordsAsync(
            DeviceConnection machine, DateTime startTime, DateTime endTime, CancellationToken ct = default);

        /// <summary>
        /// 设备探活（主动查询设备时间，开销最小的 SDK 调用之一）。
        /// 不受会话降级短路影响，由调用方（看门狗）根据结果决定是否恢复/降级。
        /// </summary>
        Task<DeviceResult> ProbeAsync(DeviceConnection machine, CancellationToken ct = default);

        #endregion

        #region 带明细的门禁写操作（返回结构化下发明细）

        /// <summary>设置门禁时间段，回传结构化明细。</summary>
        Task<DeviceResult<DoorIssueDetail>> SetDoorTimeWithDetailAsync(
            DeviceConnection machine, DoorData data, CancellationToken ct = default);

        /// <summary>下发假日组 + 假日计划，回传结构化明细。</summary>
        Task<DeviceResult<List<HolidayIssueDetail>>> SetDoorHolidayWithDetailAsync(
            DeviceConnection machine, List<HolidayGroupData> groups, int doorNo, CancellationToken ct = default);

        #endregion
    }
}
