namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos
{
    /// <summary>处理结果明细（平台回执口径）</summary>
    public class returnErrorModel
    {
        public Guid Id { get; set; }
        public int DataId { get; set; }
        public string Err { get; set; } = string.Empty;
        public int ErrCode { get; set; }
    }
}
