using System.ComponentModel;

namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos
{
    /// <summary>假日计划数据（平台口径）</summary>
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
}
