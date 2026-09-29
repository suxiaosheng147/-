using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace DaHuaMachineDocking.Model
{
    /// <summary>
    /// 
    /// </summary>
    internal class ReadCardInput
    {

        /// <summary>
        /// 
        /// </summary>
        [DisplayName("用户类型")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public int UserType { get; set; }


        /// <summary>
        ///  凯尔平台的用户ID（根据用户类型分别为学生ID、家长ID、职工ID）
        /// </summary>
        [DisplayName("凯尔平台的用户ID")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public long UserId { get; set; }


        /// <summary>
        /// 进出状态（true：进，false：出，null：未知）
        /// </summary>
        [DisplayName("进出状态")]
        public bool? InOut { get; set; }
        /// <summary>
        /// 进出时间
        /// </summary>
        [DisplayName("进出时间")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public DateTime InOutTime { get; set; }
        /// <summary>
        /// 卡号
        /// </summary>
        [DisplayName("卡号")]
        [StringLength(10, ErrorMessage = "{0}长度超过{1}位")]
        public string Card { get; set; } = "";
        /// <summary>
        /// 抓拍图（必须外网能访问）
        /// </summary>
        [DisplayName("抓拍图")]
        [StringLength(200, ErrorMessage = "{0}长度超过{1}位")]
        public string SnapUrl { get; set; } = "";
        /// <summary>
        /// 体温（摄氏度，若无数据传null）
        /// </summary>
        [DisplayName("体温")]
        public double? Temperature { get; set; }

      

        /// <summary>
        /// 凯尔平台机器编号
        /// </summary>
        [DisplayName("凯尔平台机器编号")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public string? MachineSN { get; set; }
    }


    public class Events
    {
        /// <summary>
        /// 事件的唯一id
        /// </summary>
        public string eventId { get; set; }

        /// <summary>
        /// 事件类型码  198914（合法卡比对通过 ） 人脸认证通过（196893）
        /// </summary>
        public string eventType { get; set; }

        /// <summary>
        /// 事件产生时间
        /// </summary>
        public string happenTime { get; set; }

        /// <summary>
        /// 设备名称
        /// </summary>
        public string srcName { get; set; }

        /// <summary>
        /// 控制器设备唯一接入编码（平台机器唯一标识）
        /// </summary>
        public string srcParentIndex { get; set; }


        /// <summary>
        /// 资源类型（人脸机，安卓版）
        /// </summary>
        public string srcType { get; set; }

        /// <summary>
        /// 事件详情
        /// </summary>
        public ExtData data { get; set; }
    }
    public class ExtData
    {


        /// <summary>
        /// 进出类型  读卡器（0或null：不限，1:进，2：出）
        /// </summary>
        public int? ExtEventInOut { get; set; }
        /// <summary>
        /// 卡号
        /// </summary>
        public string ExtEventCardNo { get; set; }

        

        /// <summary>
        /// 人员编号，（平台唯一标识）
        /// </summary>
        public string ExtEventPersonNo { get; set; }

        /// <summary>
        /// 图片的url
        /// </summary>
        public string ExtEventPictureURL { get; set; }

        /// <summary>
        /// 用户类型
        /// </summary>
        public int UserType { get; set; }

        /// <summary>
        /// 刷卡时间
        /// </summary>
        public string Time { get; set; }

        /// <summary>
        /// 图片的绝对地址
        /// </summary>
        public string ExtEventPicture { get; set; }
    }
}
