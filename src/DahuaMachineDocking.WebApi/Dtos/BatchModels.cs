using System.ComponentModel.DataAnnotations;
using DahuaMachineDocking.Sdk;

namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>人员批量下发请求（外层带设备与人员类型，明细里不再重复）。</summary>
    public class PersonBatchIssueRequest
    {
        /// <summary>设备标识（必填）。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>人员类型：01=学生/幼儿，02=家长，03=职工。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "人员类型 PersonType 必填")]
        public string PersonType { get; set; } = string.Empty;

        /// <summary>批量明细（1 ~ MaxBatchSize 条）。</summary>
        [Required]
        [MinLength(1, ErrorMessage = "批量明细 Items 至少 1 条")]
        public List<PersonBatchItem> Items { get; set; } = new();
    }

    /// <summary>人员批量明细项。</summary>
    public class PersonBatchItem : IValidatableObject
    {
        /// <summary>平台人员 ID。</summary>
        [Range(1, int.MaxValue, ErrorMessage = "平台人员 ID PersonId 必须大于 0")]
        public int PersonId { get; set; }

        /// <summary>人员姓名。</summary>
        public string PersonName { get; set; } = string.Empty;

        /// <summary>性别：true=男，false=女。</summary>
        public bool? Sex { get; set; }

        /// <summary>门禁号 / 门号（写入设备的开门时段索引）。与 <see cref="NTimeSectionNo"/> 至少传一个。</summary>
        [Range(0, 63, ErrorMessage = "门禁号 Door 取值范围 0-63")]
        public int? Door { get; set; }

        /// <summary>开门时段索引列表（对应设备 nTimeSectionNo，最多 32 个、每项 0-63）。</summary>
        [TimeSectionNoList]
        public List<int>? NTimeSectionNo { get; set; }

        /// <summary>幼儿编号（可选）。</summary>
        public string? Code { get; set; }

        /// <summary>班级 ID（可选）。</summary>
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

    /// <summary>卡批量下发请求。</summary>
    public class CardBatchIssueRequest
    {
        /// <summary>设备标识（必填）。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>人员类型：01/02/03。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "人员类型 PersonType 必填")]
        public string PersonType { get; set; } = string.Empty;

        /// <summary>批量明细（1 ~ MaxBatchSize 条）。</summary>
        [Required]
        [MinLength(1, ErrorMessage = "批量明细 Items 至少 1 条")]
        public List<CardBatchItem> Items { get; set; } = new();
    }

    /// <summary>卡批量明细项。</summary>
    public class CardBatchItem
    {
        /// <summary>平台人员 ID。</summary>
        [Range(1, int.MaxValue, ErrorMessage = "平台人员 ID PersonId 必须大于 0")]
        public int PersonId { get; set; }

        /// <summary>卡号。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "卡号 CardId 必填")]
        public string CardId { get; set; } = string.Empty;
    }

    /// <summary>人脸批量下发请求。</summary>
    public class FaceBatchIssueRequest
    {
        /// <summary>设备标识（必填）。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>人员类型：01/02/03。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "人员类型 PersonType 必填")]
        public string PersonType { get; set; } = string.Empty;

        /// <summary>批量明细（1 ~ MaxBatchSize 条）。</summary>
        [Required]
        [MinLength(1, ErrorMessage = "批量明细 Items 至少 1 条")]
        public List<FaceBatchItem> Items { get; set; } = new();
    }

    /// <summary>人脸批量明细项。</summary>
    public class FaceBatchItem
    {
        /// <summary>平台人员 ID。</summary>
        [Range(1, int.MaxValue, ErrorMessage = "平台人员 ID PersonId 必须大于 0")]
        public int PersonId { get; set; }

        /// <summary>人脸照片地址（外网可访问）。</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "照片地址 PhotoUrl 必填")]
        public string PhotoUrl { get; set; } = string.Empty;
    }

    /// <summary>批量任务的结果明细（随任务详情返回）。</summary>
    public sealed class BatchTaskResultData
    {
        /// <summary>设备标识。</summary>
        public string? DeviceSn { get; set; }

        /// <summary>明细总数。</summary>
        public int Total { get; set; }

        /// <summary>成功条数。</summary>
        public int Succeeded { get; set; }

        /// <summary>失败条数。</summary>
        public int Failed { get; set; }

        /// <summary>逐条结果。</summary>
        public List<BatchItemResult> Items { get; set; } = new();
    }

    /// <summary>批量任务的单条结果。</summary>
    public sealed class BatchItemResult
    {
        /// <summary>业务键（人员 ID / 卡号 / 设备用户 ID）。</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>是否成功。</summary>
        public bool Success { get; set; }

        /// <summary>失败原因（成功为 null）。</summary>
        public string? Message { get; set; }

        /// <summary>错误分类（失败时）。</summary>
        public string? ErrorCode { get; set; }
    }
}
