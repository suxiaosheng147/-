using System.ComponentModel.DataAnnotations;
using System.Runtime.InteropServices;

namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 查询单个人员/人脸（设备标识 + 人员类型 + 人员ID）
    /// </summary>
    public class QueryPersonRequest : DeviceScopedRequest
    {
    }

    /// <summary>
    /// 查询单张卡
    /// </summary>
    public class QueryCardRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 卡号（十进制，与下发时一致）
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "卡号 CardId 必填")]
        public string CardId { get; set; } = string.Empty;
    }

    /// <summary>
    /// 按设备查询（列表类）
    /// </summary>
    public class DeviceQueryRequest
    {
        /// <summary>
        /// 设备标识（设备 SN / 平台机器编号）——必填
        /// </summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>
        /// 最多返回条数（列表类接口，默认 200，上限 1000）
        /// </summary>
        public int Take { get; set; } = 200;
    }

    /// <summary>
    /// 设备上的人员信息
    /// </summary>
    public class PersonInfoModel
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>设备侧完整用户ID（形如 10123-SN001）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>平台人员类型（01/02/03）</summary>
        public string PersonType { get; set; } = string.Empty;

        /// <summary>平台人员ID</summary>
        public int PersonId { get; set; }

        /// <summary>设备上是否存在该人员</summary>
        public bool Exists { get; set; }

        /// <summary>姓名</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>用户类型（设备枚举：NORMAL/BLACKLIST/GUEST/…）</summary>
        public string UserType { get; set; } = string.Empty;

        /// <summary>用户状态：0=正常，1=冻结</summary>
        public uint UserStatus { get; set; }

        /// <summary>用户状态文本</summary>
        public string StatusText { get; set; } = string.Empty;

        /// <summary>性别</summary>
        public string Sex { get; set; } = string.Empty;

        /// <summary>学号</summary>
        public string StudentNo { get; set; } = string.Empty;

        /// <summary>班级信息</summary>
        public string ClassInfo { get; set; } = string.Empty;

        /// <summary>有效期开始</summary>
        public DateTime? ValidBeginTime { get; set; }

        /// <summary>有效期结束</summary>
        public DateTime? ValidEndTime { get; set; }

        /// <summary>有权限的门数量</summary>
        public int DoorNum { get; set; }

        /// <summary>有权限的门序号</summary>
        public List<int> Doors { get; set; } = new();

        /// <summary>有效开门时间段数量</summary>
        public int TimeSectionNum { get; set; }

        /// <summary>设备返回的原始错误信息（查询失败时）</summary>
        public string? Error { get; set; }


        /// <summary>有效开门时间段数量</summary>
        public string szUserTimeSections { get; set; }


        /// <summary>有效开门时间段数量</summary>
        public int[] nTimeSectionNo { get; set; }


        
      
        public int nSpecialDaysScheduleNum { get; set; }

        public int[] nSpecialDaysSchedule { get; set; }
    }

    /// <summary>
    /// 设备上的卡信息
    /// </summary>
    public class CardInfoModel
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>设备侧卡号（8字节反序16进制，形如 40E20100）</summary>
        public string DeviceCardNo { get; set; } = string.Empty;

        /// <summary>平台侧十进制卡号（能反推时给出）</summary>
        public string? CardNo { get; set; }

        /// <summary>绑定的用户ID（形如 10123-SN001）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>卡类型</summary>
        public string CardType { get; set; } = string.Empty;

        /// <summary>卡状态</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>设备上是否存在该卡</summary>
        public bool Exists { get; set; }

        /// <summary>记录创建时间（列表查询时可能为空）</summary>
        public DateTime? CreateTime { get; set; }

        /// <summary>设备返回的原始错误信息（查询失败时）</summary>
        public string? Error { get; set; }
    }

    /// <summary>
    /// 设备上的人脸信息
    /// </summary>
    public class FaceInfoModel
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>设备侧完整用户ID（形如 10123-SN001）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>设备上是否存在该人员的人脸</summary>
        public bool Exists { get; set; }

        /// <summary>人脸照片（模板）数量</summary>
        public int PhotoCount { get; set; }

        /// <summary>各张照片的字节数</summary>
        public List<int> PhotoSizes { get; set; } = new();

        /// <summary>设备返回的原始错误信息（查询失败时）</summary>
        public string? Error { get; set; }
    }

    /// <summary>
    /// 设备上的人脸照片：按工号（PersonId）查询后取回的照片字节
    /// </summary>
    public class FacePhotoModel
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>设备侧完整用户ID（形如 10123-SN001）</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>设备上是否存在该人员的人脸照片</summary>
        public bool Exists { get; set; }

        /// <summary>平台人员 ID（工号）</summary>
        public int PersonId { get; set; }

        /// <summary>平台人员类型（01/02/03）</summary>
        public string PersonType { get; set; } = string.Empty;

        /// <summary>照片字节数</summary>
        public int Size { get; set; }

        /// <summary>照片字节（JPEG）</summary>
        public byte[] Photo { get; set; } = Array.Empty<byte>();

        /// <summary>设备返回的原始错误信息（查询失败时）</summary>
        public string? Error { get; set; }
    }
}
