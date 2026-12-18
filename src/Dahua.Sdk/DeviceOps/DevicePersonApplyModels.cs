namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备人员组合下发入参（底座通用能力，不含任何平台语义）。
    /// 底层依次调用人员基本信息 → 卡 → 人脸，由调用方决定发哪些段。
    /// </summary>
    public sealed class DevicePersonApplyInput
    {
        /// <summary>设备侧用户 ID（完整值，由调用方拼装）</summary>
        public string DeviceUserId { get; init; } = string.Empty;

        /// <summary>姓名</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>门禁 Code（逗号分隔）</summary>
        public string DoorCode { get; init; } = string.Empty;

        /// <summary>假日计划编号</summary>
        public IReadOnlyList<int>? HolidayPeriodCode { get; init; }

        /// <summary>卡号（为空则不发卡）</summary>
        public string? CardId { get; init; }

        /// <summary>人脸照片地址（为空则不发人脸）</summary>
        public string? PhotoUrl { get; init; }
    }

    /// <summary>设备人员组合下发单项明细</summary>
    public sealed class DevicePersonDetailResult
    {
        public bool Success { get; set; }

        public string? ErrorMessage { get; set; }
    }

    /// <summary>设备人员组合下发明细（信息/卡/人脸三段）</summary>
    public sealed class DevicePersonApplyDetail
    {
        public bool Success { get; set; }

        public DevicePersonDetailResult? InfoResult { get; set; }

        public DevicePersonDetailResult? CardResult { get; set; }

        public DevicePersonDetailResult? FaceResult { get; set; }
    }
}
