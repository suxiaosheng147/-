using System.ComponentModel;

namespace DahuaMachineDocking.WebApi.Dtos.DeviceModels
{
    /// <summary>处理结果明细：设备下发口径</summary>
    public class returnErrorModel
    {
        /// <summary>数据唯一标识</summary>
        public Guid Id { get; set; }

        /// <summary>平台数据ID（回传处理结果时用于定位）</summary>
        public int DataId { get; set; }

        /// <summary>结果说明：ErrCode 为 0 时是成功提示，否则是失败原因</summary>
        public string Err { get; set; }

        /// <summary>错误码：0=成功，非 0=失败</summary>
        public int ErrCode { get; set; }
    }

    /// <summary>门禁数据（设备下发口径）</summary>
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

    /// <summary>周计划时间段（设备下发口径）</summary>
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

    /// <summary>
    /// 假日计划数据（每一个机器或者学校分配）
    /// </summary>

    /// <summary>假日组数据（设备下发口径）</summary>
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

    /// <summary>
    /// 假日计划数据
    /// </summary>

    /// <summary>假日计划数据（设备下发口径）</summary>
    public class HolidayPeriodData
    {

        /// <summary>
        /// 假日计划编号  必填  不能重复
        /// </summary>
        public string HolidayPlanNo { get; set; }

        /// <summary>
        /// 假日计划开始时间 年月日   2017-01-01T 00:00:00
        /// </summary>
        public string StartDate { get; set; }

        /// <summary>
        /// 假日计划结束时间 年月日   2017-01-01T 00:00:00
        /// </summary>
        public string EndDate { get; set; }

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

   
    /// <summary>
    /// 平台请假同步数据
    /// </summary>

    /// <summary>人员有效期数据（设备下发口径）</summary>
    public class Person
    {
        /// <summary>
        /// 人员类型（01：学生，02：家长，03：职工）
        /// </summary>
        public string PersonType { get; set; }

        /// <summary>
        /// 平台人员ID
        /// </summary>
        public int PersonId { get; set; }


        /// <summary>
        /// 人员名称
        /// </summary>
        public string PersonName { get; set; }


        /// <summary>
        /// 开始时间（格式：yyyy-MM-ddTHH:mm:ss）
        /// </summary>
        public string BeginTime { get; set; }

        /// <summary>
        /// 结束时间（格式：yyyy-MM-ddTHH:mm:ss）
        /// </summary>
        public string EndTime { get; set; }

        /// <summary>
        /// 计划模板
        /// </summary>
        public string PlanTemplateNo { get; set; }

        /// <summary>
        /// /*req, bool, 使能有效期, desc:false-不使能，true-使能*/
        /// </summary>
        public bool ValidEnable { get; set; }


        /// <summary>
        /// 假日组
        /// </summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];
    }
}
