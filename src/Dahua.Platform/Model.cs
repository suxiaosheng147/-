
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;

namespace DahuaMachineDocking.Platform
{
    public class im_HKTempLoginMachine
    {
        public int Id { get; set; }

        public int LoginId { get; set; }

        public int CompanyID { get; set; }
        public string MachineSN { get; set; }

        public DateTime AddTime { get; set; }

        public int MId { get; set; }

        public int iUserID { get; set; }
    }

    public class im_HKMachineIsLogout
#pragma warning restore IDE1006 // 命名样式
    {
        public int Id { get; set; }

        public bool IsNeedLogout { get; set; }
    }

    public class im_machine
    {
        public int Id { get; set; }

        public int? Yeyid { get; set; }

        public int? CompanyID { get; set; }
        /// <summary>
        /// 平台机器是否开启 Http 监听
        /// </summary>
        public int MachineNum { get; set; }

        public string? Password { get; set; }

        public int? Type { get; set; }

        public string MachineSN { get; set; }

        public string Mobile { get; set; }

        public bool? SmsOn { get; set; }

        public bool DoorOn { get; set; }= false;

        public bool? Baoduji { get; set; }

        public string UserAgent { get; set; }

        public DateTime? LinkTime { get; set; }

        public int Place { get; set; }

        public DateTime? LastReadTime { get; set; }

        public string Ip { get; set; }

        public string Port { get; set; }

        /// <summary>
        /// 是否校验卡号，true：是，false：否
        /// </summary>
        public bool IsReadCard { get; set; }
        /// <summary>
        /// 读卡器（0或null：不限，1:进，2：出）
        /// </summary>
        public int? ReadCardMachine { get; set; }
        /// <summary>
        /// 平台机器登录 ID
        /// </summary>
        public int? HKLoginId { get; set; }


        public string adminId { get; set; }
        public string adminName { get; set; }
        public string adminPwd { get; set; }


        public Device? Device { get; set; }


    }

    public class Record
    {
        public string dataId { get; set; }
        public string err { get; set; }
        public DateTime time { get; set; }
    }

    public class picture_path_uri
    {
        public string FILE_PATH { get; set; }
        public string URI { get; set; }
        public string URI_SHA256 { get; set; }
        public string Remark { get; set; }
        public bool IS_TOKEN { get; set; }
    }

    public class SnapData
    {
        public DateTime InOutTime { get; set; }
        public string Snap { get; set; }
        public string UserID { get; set; }
        public string CardID { get; set; }
        public float Temperature { get; set; }
        public int ReadCardMachine { get; set; }

        public string Url { get; set; }
    }

    public class Card
    {
        public string ConfigCmd { get; set; }
        public string ConfigParam1 { get; set; }
        public string ConfigParam2 { get; set; }
        public string ConfigParam3 { get; set; }
        public string ConfigParam4 { get; set; }
    }

    public class Time
    {
        public int startHour { get; set; }
        public int startMin { get; set; }
        public int endHour { get; set; }
        public int endMin { get; set; }
    }

}
