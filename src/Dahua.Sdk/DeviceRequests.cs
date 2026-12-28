using System.ComponentModel.DataAnnotations;

namespace DahuaMachineDocking.Sdk
{
    /// <summary>
    /// 校验开门时段索引列表（对应设备 <c>nTimeSectionNo</c>）：最多 32 项，每项 0-63。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class TimeSectionNoListAttribute : ValidationAttribute
    {
        /// <summary>设备 <c>nTimeSectionNo</c> 数组容量。</summary>
        public const int MaxCount = 32;

        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (value is not IEnumerable<int> list)
            {
                return ValidationResult.Success;
            }

            var items = list.ToList();
            if (items.Count > MaxCount)
            {
                return new ValidationResult($"开门时段索引 nTimeSectionNo 最多 {MaxCount} 个");
            }

            if (items.Any(v => v is < 0 or > 63))
            {
                return new ValidationResult("开门时段索引 nTimeSectionNo 取值范围 0-63");
            }

            return ValidationResult.Success;
        }
    }

    /// <summary>
    /// 人员类型（平台口径 ↔ 设备下发前缀）
    /// </summary>
    public static class PersonTypes
    {
        /// <summary>学生/幼儿</summary>
        public const string Student = "01";

        /// <summary>家长</summary>
        public const string Parent = "02";

        /// <summary>职工</summary>
        public const string Staff = "03";

        /// <summary>
        /// 平台人员类型（01/02/03）转换为设备侧用户 ID 前缀（10/20/30）。
        /// </summary>
        public static string ToDevicePrefix(string? personType) => personType?.Trim() switch
        {
            "01" => "10",
            "02" => "20",
            "03" => "30",
            _ => throw new ArgumentException($"不支持的人员类型：{personType}（仅支持 01/02/03）")
        };
    }

    /// <summary>
    /// 所有需要操作设备的接口的公共入参：设备标识（设备 SN / 平台机器编号）必填。
    /// </summary>
    public abstract class DeviceScopedRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 人员类型：01=学生/幼儿，02=家长，03=职工
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "人员类型 PersonType 必填")]
        public string PersonType { get; set; } = string.Empty;

        /// <summary>
        /// 平台人员 ID
        /// </summary>
        [Range(1, int.MaxValue, ErrorMessage = "平台人员 ID PersonId 必须大于 0")]
        public int PersonId { get; set; }
    }

    /// <summary>
    /// 下发人员基本信息（新增/修改），不含卡与人脸。
    /// 卡请调用 /api/access-control/cards/issue，人脸请调用 /api/access-control/faces/issue。
    /// </summary>
    public class IssuePersonRequest : DeviceScopedRequest, IValidatableObject
    {
        /// <summary>
        /// 人员姓名
        /// </summary>
        public string PersonName { get; set; } = string.Empty;

        /// <summary>
        /// 性别：true=男，false=女
        /// </summary>
        public bool? Sex { get; set; }

        /// <summary>
        /// 门禁号 / 门号：写入设备的开门时段索引 nTimeSectionNo[0]，
        /// 需填设备上已配置的时段编号；与 <see cref="NTimeSectionNo"/> 至少传一个，
        /// 同时传时以 <see cref="NTimeSectionNo"/> 为准。
        /// </summary>
        [Range(0, 63, ErrorMessage = "门禁号 Door 取值范围 0-63")]
        public int? Door { get; set; }

        /// <summary>
        /// 开门时段索引列表（对应设备 nTimeSectionNo，最多 32 个、每项 0-63）。
        /// 用于一次下发多个门/时段；不传时回退为 <c>[Door ?? 0]</c>。
        /// </summary>
        [TimeSectionNoList]
        public List<int>? NTimeSectionNo { get; set; }

        /// <summary>
        /// 幼儿编号（可选）
        /// </summary>
        public string? Code { get; set; }

        /// <summary>
        /// 班级ID（可选）
        /// </summary>
        public int ClassId { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Door is null && (NTimeSectionNo is null || NTimeSectionNo.Count == 0))
            {
                yield return new ValidationResult(
                    "门禁号 Door 或开门时段索引 nTimeSectionNo 至少填一个",
                    [nameof(Door), nameof(NTimeSectionNo)]);
            }
        }
    }

    /// <summary>
    /// 删除人员
    /// </summary>
    public class DeletePersonRequest : DeviceScopedRequest
    {
    }

    /// <summary>
    /// 下发卡（新增/修改）
    /// </summary>
    public class IssueCardRequest : DeviceScopedRequest
    {
        /// <summary>
        /// 卡号
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "卡号 CardId 必填")]
        public string CardId { get; set; } = string.Empty;
    }

    /// <summary>
    /// 删除卡
    /// </summary>
    public class DeleteCardRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 卡号
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "卡号 CardId 必填")]
        public string CardId { get; set; } = string.Empty;
    }

    /// <summary>
    /// 下发人脸
    /// </summary>
    public class IssueFaceRequest : DeviceScopedRequest
    {
        /// <summary>
        /// 人脸照片地址（外网可访问）
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "照片地址 PhotoUrl 必填")]
        public string PhotoUrl { get; set; } = string.Empty;
    }

    /// <summary>
    /// 删除人脸
    /// </summary>
    public class DeleteFaceRequest : DeviceScopedRequest
    {
    }

    /// <summary>
    /// 设置门禁时间段/计划
    /// </summary>
    public class SetDoorTimeRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 门禁组号（对应设备上的 groupID / 计划模板编号）
        /// </summary>
        [Range(1, 255, ErrorMessage = "门禁组号 GroupId 取值范围 1-255")]
        public int GroupId { get; set; }

        /// <summary>
        /// 操作方法：1=新增，2=修改，3=删除
        /// </summary>
        public int Method { get; set; } = 1;

        /// <summary>
        /// 门禁名称
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>时间段1 开始（HH:mm:ss）</summary>
        public string FromTime1 { get; set; } = string.Empty;
        /// <summary>时间段1 结束（HH:mm:ss）</summary>
        public string ToTime1 { get; set; } = string.Empty;
        /// <summary>时间段2 开始</summary>
        public string FromTime2 { get; set; } = string.Empty;
        /// <summary>时间段2 结束</summary>
        public string ToTime2 { get; set; } = string.Empty;
        /// <summary>时间段3 开始</summary>
        public string FromTime3 { get; set; } = string.Empty;
        /// <summary>时间段3 结束</summary>
        public string ToTime3 { get; set; } = string.Empty;
        /// <summary>时间段4 开始</summary>
        public string FromTime4 { get; set; } = string.Empty;
        /// <summary>时间段4 结束</summary>
        public string ToTime4 { get; set; } = string.Empty;

        /// <summary>
        /// 周计划时间段（按周几设置）
        /// </summary>
        public List<TimePeriod>? TimePeriods { get; set; }

        /// <summary>
        /// 假日组数据
        /// </summary>
        public List<HolidayGroupData>? HolidayGroupDatas { get; set; }
    }

    /// <summary>
    /// 设备全量初始化（清空人员/卡/人脸 + 下发门禁模板）
    /// </summary>
    public class DeviceInitRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;
    }

    /// <summary>
    /// 查询门禁（考勤）记录
    /// </summary>
    public class QueryAttendanceRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 查询开始时间
        /// </summary>
        [Required(ErrorMessage = "开始时间 StartTime 必填")]
        public DateTime StartTime { get; set; }

        /// <summary>
        /// 查询结束时间
        /// </summary>
        [Required(ErrorMessage = "结束时间 EndTime 必填")]
        public DateTime EndTime { get; set; }
    }

    /// <summary>
    /// 修改人员在设备上的门权限（可通行的门、开门时段、假日计划、首卡权限）。
    /// 索引需与设备上已配置的门序 / 时段 / 假日计划下标对应。
    /// </summary>
    public class SetPersonPermissionRequest : DeviceScopedRequest
    {
        /// <summary>
        /// 人员姓名（可选：留空则读取设备上的现有姓名，避免覆盖丢失）
        /// </summary>
        public string? PersonName { get; set; }

        /// <summary>
        /// 有权限的门序号（至少一个）
        /// </summary>
        [Required(ErrorMessage = "门序号 Doors 必填")]
        [MinLength(1, ErrorMessage = "门序号 Doors 至少填一个")]
        public List<int> Doors { get; set; } = new();

        /// <summary>
        /// 开门时段索引（可选：留空则沿用 [0]）
        /// </summary>
        public List<int>? TimeSections { get; set; }

        /// <summary>
        /// 假日计划索引（可选）
        /// </summary>
        public List<int>? SpecialDays { get; set; }

        /// <summary>
        /// 首卡权限门序号（可选：留空表示不启用首卡权限）
        /// </summary>
        public List<int>? FirstEnterDoors { get; set; }

        /// <summary>
        /// 有效期开始（可选）
        /// </summary>
        public DateTime? ValidBeginTime { get; set; }

        /// <summary>
        /// 有效期结束（可选）
        /// </summary>
        public DateTime? ValidEndTime { get; set; }
    }
}
