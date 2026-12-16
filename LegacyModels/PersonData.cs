using Newtonsoft.Json;
using System.ComponentModel;

namespace DaHuaMachineDocking
{
    /// <summary>
    /// 人员操作方法
    /// </summary>
    public enum PersonMethod
    {
        /// <summary>增加</summary>
        Add = 1,

        /// <summary>修改</summary>
        Update = 2,

        /// <summary>删除</summary>
        Delete = 3,
    }

    /// <summary>
    /// 人员数据（平台同步 / 设备下发共用）。
    ///
    /// 属性名语义化；通过 <see cref="JsonPropertyAttribute"/> 保持与平台接口原有 JSON 字段名一致，
    /// 因此模型重命名不影响平台对接协议。
    /// </summary>
    public class PersonData
    {
        #region 标识

        /// <summary>平台下发的更新数据ID（回传处理结果时使用）</summary>
        [JsonProperty("dataId")]
        public int DataId { get; set; }

        /// <summary>平台人员ID</summary>
        [JsonProperty("webId")]
        public int PersonId { get; set; }

        /// <summary>数据唯一标识</summary>
        [JsonProperty("Id")]
        public Guid Id { get; set; }

        #endregion

        #region 人员信息

        /// <summary>姓名</summary>
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>性别：true=男，false=女</summary>
        [JsonProperty("sex")]
        public bool Sex { get; set; }

        /// <summary>班级ID</summary>
        [JsonProperty("classId")]
        public int ClassId { get; set; }

        /// <summary>人员编号（幼儿编号）</summary>
        [JsonProperty("code")]
        public string? Code { get; set; }

        /// <summary>幼儿名称</summary>
        [JsonProperty("childName")]
        public string? ChildName { get; set; }

        /// <summary>与幼儿的关系</summary>
        [JsonProperty("relationship")]
        public string? Relationship { get; set; }

        #endregion

        #region 门禁

        /// <summary>门禁号：写入设备用户的开门时段索引 nTimeSectionNo[0]</summary>
        [JsonProperty("door")]
        public int Door { get; set; }

        /// <summary>
        /// 假日组
        /// </summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];
        #endregion

        #region 卡

        /// <summary>卡号（十进制，非空时下发到设备）</summary>
        [JsonProperty("cardId")]
        public string CardId { get; set; } = string.Empty;

        /// <summary>旧卡号（修改时先删除旧卡）</summary>
        [JsonProperty("oldCardId")]
        public string? OldCardId { get; set; }

        #endregion

        #region 人脸

        /// <summary>人脸照片地址</summary>
        [JsonProperty("photoPath")]
        public string PhotoUrl { get; set; } = string.Empty;

        /// <summary>是否需要更新人脸照片</summary>
        [JsonProperty("updatePhoto")]
        public bool UpdatePhoto { get; set; }

        #endregion

        #region 操作

        /// <summary>操作方法：增加 / 修改 / 删除</summary>
        [JsonProperty("method")]
        public PersonMethod Method { get; set; }

        #endregion

        /// <summary>图片数据（不参与 JSON 序列化）</summary>
        [JsonIgnore]
        public byte[]? ImageData;
    }
}
