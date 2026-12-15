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

    /// <summary>
    /// 查询设备上的人员列表（分页）。
    /// <para>
    /// 不带过滤条件时走<b>设备侧真分页</b>（<c>StartFindUserInfo</c> + <c>DoFindUserInfo</c> 的
    /// <c>nStartNo</c> 直接定位起始序号），只取当前页，开销与翻页深度无关。
    /// </para>
    /// <para>
    /// 带 <see cref="Keyword"/> / <see cref="EmployeeNos"/> / <see cref="PersonType"/> 时，
    /// 大华 SDK 不支持按姓名/类型做设备侧过滤，只能按 <see cref="MaxScanCount"/> 上限扫描后内存过滤再切片——
    /// 这是"有过滤条件"与"翻页高效"不可兼得的取舍，接口返回值里 <c>Total</c> 也是过滤后的条数。
    /// </para>
    /// </summary>
    public class QueryPersonListRequest
    {
        /// <summary>设备标识（设备 SN / 平台机器编号）——必填</summary>
        [Required(AllowEmptyStrings = false, ErrorMessage = "设备标识 DeviceSn 必填")]
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>页码（从 1 开始）</summary>
        public int PageIndex { get; set; } = 1;

        /// <summary>每页条数（1~200，默认 50）</summary>
        public int PageSize { get; set; } = 50;

        /// <summary>关键字：设备侧 UserID 或姓名模糊匹配（可选）</summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 平台工号列表（如 <c>10123</c>），精确匹配设备侧 UserID 的 <c>{工号}-{设备SN}</c> 部分。
        /// <para>传了它就忽略 <see cref="Keyword"/>。</para>
        /// </summary>
        public List<string>? EmployeeNos { get; set; }

        /// <summary>人员类型（01/02/03，可选）：按设备侧 UserID 前缀（10/20/30）过滤</summary>
        public string? PersonType { get; set; }

        /// <summary>带过滤条件时的最大扫描条数（默认 1000，上限 5000）</summary>
        public int MaxScanCount { get; set; } = 1000;
    }

    /// <summary>设备上的人员列表（分页结果）。</summary>
    public class PersonListResult
    {
        /// <summary>设备标识</summary>
        public string DeviceSn { get; set; } = string.Empty;

        /// <summary>符合条件总数（无过滤时取设备侧 nTotalCount；有过滤时为过滤后的条数）</summary>
        public int Total { get; set; }

        /// <summary>页码（从 1 开始）</summary>
        public int PageIndex { get; set; }

        /// <summary>每页条数</summary>
        public int PageSize { get; set; }

        /// <summary>当前页人员</summary>
        public List<PersonInfoModel> Items { get; set; } = new();

        /// <summary>是否因扫描上限被截断（有过滤条件且设备人数超过上限时为 true）</summary>
        public bool Truncated { get; set; }
    }
}
