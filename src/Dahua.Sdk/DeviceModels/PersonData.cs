using System.ComponentModel;

namespace DahuaMachineDocking.Sdk.DeviceModels
{
    /// <summary>人员操作方法（设备侧口径）</summary>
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
    /// 人员数据（设备下发口径）：字段与历史模型一致，不参与平台 JSON 序列化
    /// </summary>
    public class PersonData
    {
        /// <summary>平台下发的更新数据ID</summary>
        public int DataId { get; set; }

        /// <summary>平台人员ID</summary>
        public int PersonId { get; set; }

        /// <summary>数据唯一标识</summary>
        public Guid Id { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>性别</summary>
        public bool Sex { get; set; }

        /// <summary>班级ID</summary>
        public int ClassId { get; set; }

        /// <summary>人员编号</summary>
        public string? Code { get; set; }

        /// <summary>幼儿名称</summary>
        public string? ChildName { get; set; }

        /// <summary>关系</summary>
        public string? Relationship { get; set; }

        /// <summary>门禁号（写入设备用户开门时段索引）</summary>
        public int Door { get; set; }

        /// <summary>
        /// 开门时段索引列表（写入设备 <c>nTimeSectionNo</c>；为空时回退为 <c>[Door]</c>）。
        /// </summary>
        public List<int>? NTimeSectionNo { get; set; }

        /// <summary>假日组</summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];

        /// <summary>卡号（十进制）</summary>
        public string CardId { get; set; } = string.Empty;

        /// <summary>旧卡号</summary>
        public string? OldCardId { get; set; }

        /// <summary>人脸照片地址</summary>
        public string PhotoUrl { get; set; } = string.Empty;

        /// <summary>是否更新人脸</summary>
        public bool UpdatePhoto { get; set; }

        /// <summary>操作方法</summary>
        public PersonMethod Method { get; set; }

        /// <summary>图片数据（不参与序列化）</summary>
        public byte[]? ImageData;
    }
}
