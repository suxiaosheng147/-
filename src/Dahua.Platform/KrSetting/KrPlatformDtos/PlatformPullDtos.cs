using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos
{
    /// <summary>人员操作方法（平台口径）</summary>
    public enum PersonMethod
    {
        /// <summary>增加</summary>
        Add = 1,

        /// <summary>修改</summary>
        Update = 2,

        /// <summary>删除</summary>
        Delete = 3,
    }

    /// <summary>人员数据（平台口径，保持 JSON 字段名）</summary>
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

    /// <summary>门禁数据（平台口径）</summary>
    public class DoorData
    {
        /// <summary>
        /// 更新数据ID，用于操作成功返回用
        /// </summary>
        public int dataId { get; set; }
        /// <summary>
        /// 群组ID（目前定为1：家长，2：职工）
        /// </summary>
        public int groupID { get; set; }

        /// <summary>
        /// 群组ID（目前定为1：家长，2：职工）
        /// </summary>
        public string name { get; set; } = "";

        /// <summary>
        /// 门禁功能是否开启（true：开启，false：关闭）
        /// </summary>
        public bool status { get; set; }
        /// <summary>
        /// 门禁打开时间（单位：秒）
        /// </summary>
        public int openTime { get; set; }
        /// <summary>
        /// 门禁开门时间段1开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string fromTime1 { get; set; }
        /// <summary>
        /// 门禁开门时间段1结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string toTime1 { get; set; }
        /// <summary>
        /// 门禁开门时间段2开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string fromTime2 { get; set; }
        /// <summary>
        /// 门禁开门时间段2结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string toTime2 { get; set; }
        /// <summary>
        /// 门禁开门时间段3开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string fromTime3 { get; set; }
        /// <summary>
        /// 门禁开门时间段3结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string toTime3 { get; set; }
        /// <summary>
        /// 门禁开门时间段4开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string fromTime4 { get; set; }
        /// <summary>
        /// 门禁开门时间段4结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string toTime4 { get; set; }
        /// <summary>
        /// 操作方法，1是增加，2是修改，3是删除
        /// </summary>
        public int method { get; set; }

        /// <summary>
        /// 时间段,如有时间段，就是设置周计划
        /// </summary>
        public List<TimePeriod> TimePeriods { get; set; }

        /// <summary>
        /// 假日组数据
        /// </summary>
        public List<HolidayGroupData> HolidayGroupDatas { get; set; }

    }

    /// <summary>周计划时间段（平台口径）</summary>
    public class TimePeriod
    {

        /// <summary>
        /// 表示周几
        /// </summary>
        public int Week { get; set; }


        /// <summary>
        /// 门禁开门时间段1开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime1 { get; set; }
        /// <summary>
        /// 门禁开门时间段1结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime1 { get; set; }
        /// <summary>
        /// 门禁开门时间段2开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime2 { get; set; }
        /// <summary>
        /// 门禁开门时间段2结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime2 { get; set; }
        /// <summary>
        /// 门禁开门时间段3开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime3 { get; set; }
        /// <summary>
        /// 门禁开门时间段3结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime3 { get; set; }
        /// <summary>
        /// 门禁开门时间段4开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime4 { get; set; }
        /// <summary>
        /// 门禁开门时间段4结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime4 { get; set; }



        /// <summary>
        /// 门禁开门时间段5开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime5 { get; set; }
        /// <summary>
        /// 门禁开门时间段5结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime5 { get; set; }
        /// <summary>
        /// 门禁开门时间段6开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime6 { get; set; }
        /// <summary>
        /// 门禁开门时间段6结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime6 { get; set; }
        /// <summary>
        /// 门禁开门时间段7开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime7 { get; set; }
        /// <summary>
        /// 门禁开门时间段7结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime7 { get; set; }
        /// <summary>
        /// 门禁开门时间段8开始时间（该时间点开始），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string FromTime8 { get; set; }
        /// <summary>
        /// 门禁开门时间段8结束时间（该时间点结束），格式为“时:分”，若为空字符串则为该时间段未做设置
        /// </summary>
        public string ToTime8 { get; set; }
    }

    /// <summary>假日组数据（平台口径）</summary>
    public class HolidayGroupData
    {

        /// <summary>
        /// HolidayGroupNo   假日分组编号 
        /// </summary>
        public string HolidayGroupNo { get; set; }

        /// <summary>
        /// 是否启用  xs: boolean, "1,0"   必填
        /// </summary>
        public int Enabled { get; set; }

        /// <summary>
        /// 群组名称（不能重复）
        /// </summary>
        public string GroupName { get; set; }

        /// <summary>
        /// 假日计划数据
        /// </summary>
        public List<HolidayPeriodData> HolidayPeriodData { get; set; }

    }

    /// <summary>门禁事件补传查询（平台口径）</summary>
    public class GetAcsEventModel
{
    /// <summary>
    /// 
    /// </summary>

    public Guid Id { get; set; }


    /// <summary>
    /// 机器id
    /// </summary>
    public int? MachineId { get; set; }

    /// <summary>
    /// 机器编码
    /// </summary>
    public string MachineSN { get; set; }


    /// <summary>
    ///  1=待下发，2=下发失败 ，3=下发成功
    /// </summary>
    public int? State { get; set; }



    /// <summary>
    /// 开始时间
    /// </summary>
    public DateTime StartTime { get; set; }

    /// <summary>
    /// 结束时间
    /// </summary>
    public DateTime EndTime { get; set; }


    /// <summary>
    /// 工号  ，（01：学生，02：家长，03：职工）+人员Id
    /// </summary>
    public string EmployeeNoString { get; set; }

    /// <summary>
    ///  {"All",0}, {"Alarm",1},{"Exception",2},{ "Operation",3},{ "Event",5}
    /// </summary>
    public int? Major { get; set; } = 5;


    /// <summary>
    ///  {"All",0},
    /// </summary>
    public int? Minor { get; set; } = 0;


    /// <summary>
    /// 是否上报数据
    /// </summary>
    public bool? IsReportData { get; set; }
    }

    /// <summary>门禁事件补传回执（平台口径）</summary>
    public class SetAcsEvent
{
    /// <summary>
    /// 数据Id
    /// </summary>
    [DisplayName("数据Id")]
    [Required(ErrorMessage = "请输入{0}的值")]
    public Guid? Id { get; set; }


    /// <summary>
    /// 状态  1=待下发，2=下发失败 ，3=下发成功
    /// </summary>
    [DisplayName("状态")]
    [Required(ErrorMessage = "请输入{0}的值")]
    public int? State { get; set; }


    /// <summary>
    /// 数据
    /// </summary>
    [DisplayName("数据")]
    [Required(ErrorMessage = "请输入{0}的值")]
    public string Data { get; set; }


    }
}
