namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 设备消息任务类型（设备任务语义，底座定义，宿主与平台共用）。
    /// </summary>
    public enum DeviceTaskType
    {
        /// <summary>下发人员（含卡与人脸）</summary>
        PersonIssue,
        PersonDelete,
        CardIssue,
        CardDelete,
        FaceIssue,
        FaceDelete,
        DoorSetTime,
        WeekScheduleSet,
        HolidaySet,
        PersonPermission,
        DeviceInit,
        PersonBatch,
        CardBatch,
        FaceBatch,
        /// <summary>队列模式 · 普通同步人员</summary>
        PlatformPersonSync,
        /// <summary>队列模式 · 认证规则人员</summary>
        PlatformAuthPersonSync,
        /// <summary>队列模式 · 门禁</summary>
        PlatformDoorSync,
        /// <summary>队列模式 · 请假</summary>
        PlatformLeaveSync
    }
}
