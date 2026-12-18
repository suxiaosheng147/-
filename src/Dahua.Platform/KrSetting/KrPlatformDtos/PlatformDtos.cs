using Newtonsoft.Json;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting.KrPlatformDtos
{
    public class UpdateData<T>
    {
        public Boolean Status { get; set; }
        public int ErrType { get; set; }
        public string Message { get; set; }
        public T Data { get; set; }
    }

    public class tv_settings
    {
        public int UpdateTime { get; set; }
        public string UpdatePassword { get; set; }
        /// <summary>
        /// 幼儿数据需更新数量
        /// </summary>
        public int childCount { get; set; }
        /// <summary>
        /// 家长数据需更新数量
        /// </summary>
        public int parentCount { get; set; }
        /// <summary>
        /// 职工数据需更新数量
        /// </summary>
        public int staffCount { get; set; }
        /// <summary>
        /// 需要初始化
        /// </summary>
        public bool needInit { get; set; }


        /// <summary>
        /// 门禁数据需更新数量
        /// </summary>
        public int doorCount { get; set; }

        /// <summary>
        /// 需要同步请假数量
        /// </summary>
        public int LeaveSyncCount { get; set; }

        /// <summary>
        /// 请假需要恢复数量
        /// </summary>
        public int LeaveResetSyncCount { get; set; }
    }

    public class SyncData
    {
        /// <summary>
        /// 需要初始化
        /// </summary>
        public bool NeedInit { get; set; }


        /// <summary>
        /// 门禁数据需更新数量
        /// </summary>
        public int DoorCount { get; set; }

        /// <summary>
        /// 需要同步请假数量
        /// </summary>
        public int LeaveSyncCount { get; set; }

        /// <summary>
        /// 请假需要恢复数量
        /// </summary>
        public int LeaveResetSyncCount { get; set; }

        /// <summary>
        /// 人员数据
        /// </summary>
        public int AuthRulePersonData { get; set; }
    }

    public class AuthRuleDoorData
    {

        /// <summary>
        /// Id
        /// </summary>
        [DisplayName("Id")]
        public Guid Id { get; set; }

        /// <summary>
        /// 
        /// </summary>
        public int Code { get; set; }


        /// <summary>
        /// 名称
        /// </summary>
        [DisplayName("名称")]
        public string Name { get; set; }

        /// <summary>
        /// 操作方法，1是增加，2是修改，3是删除
        /// </summary>
        public int Method { get; set; }

        /// <summary>
        /// 时间段,如有时间段，就是设置周计划
        /// </summary>
        public List<TimePeriod> TimePeriods { get; set; }

        /// <summary>
        /// 假日组数据
        /// </summary>
        public List<HolidayGroupData> HolidayGroupDatas { get; set; }

    }

    public class SyncPersonDataPage
    {

        /// <summary>
        /// ID
        /// </summary>
        [DisplayName("ID")]
        public Guid Id { get; set; }



        /// <summary>
        /// 人员ID
        /// </summary>
        [DisplayName("人员ID")]
        public int? PersonId { get; set; }

        /// <summary>
        /// 人员类型
        /// </summary>
        [DisplayName("人员类型")]
        public string PersonType { get; set; }

        /// <summary>
        /// 人员名字
        /// </summary>
        [DisplayName("人员名字")]
        public string PersonName { get; set; }

        /// <summary>
        /// 门禁Code,以英文逗号分隔，最多5个
        /// </summary>
        [DisplayName("门禁Code")]
        public string DoorCode { get; set; }

        /// <summary>
        /// 假日组
        /// </summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];


        /// <summary>
        /// 假日计划编号
        /// </summary>
        [DisplayName("假日计划编号")]
        public List<int> HolidayPeriodCode { get; set; }

        /// <summary>
        /// 图片地址
        /// </summary>
        [StringLength(255)]
        [DisplayName("图片地址")]
        public string Pic { get; set; }

        /// <summary>
        /// 是否更新图片
        /// </summary>
        [DisplayName("是否更新图片")]
        public bool IsUpdatePic { get; set; }

        /// <summary>
        /// 机器id
        /// </summary>
        [DisplayName("机器id")]
        public int? MachineId { get; set; }

        /// <summary>
        /// 机器编码
        /// </summary>
        [DisplayName("机器编码")]
        public string MachineSN { get; set; }

        /// <summary>
        /// 性别
        /// </summary>
        [DisplayName("人员类型")]
        public bool? Sex { get; set; }


        /// <summary>
        /// 卡号
        /// </summary>
        [DisplayName("卡号")]
        public string CardId { get; set; } = "";




        /// <summary>
        /// 1是增加，2是修改，3是删除
        /// </summary>
        [DisplayName("Method")]
        public int? Method { get; set; }


        /// <summary>
        /// 源Id
        /// </summary>
        public string SourceId_List { get; set; }    // 存 list 的 Id

        /// <summary>
        /// 源Id1
        /// </summary>
        public string SourceId_List1 { get; set; }   // 存 list1 的 Id

    }

    public class HaiKangLeaveSyncData
    {
        /// <summary>
        /// 数据ID
        /// </summary>
        public Guid Id { get; set; }
        /// <summary>
        /// 人员类型（01：学生，02：家长，03：职工）
        /// </summary>
        public string PersonType { get; set; }
        /// <summary>
        /// 平台人员ID
        /// </summary>
        public int PersonId { get; set; }

        /// <summary>
        /// 平台人员名称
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
        /// 假日组
        /// </summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];
    }

    public class LeaveSyncData
    {
        /// <summary>
        /// 数据ID
        /// </summary>
        public Guid Id { get; set; }
        /// <summary>
        /// 人员类型（01：学生，02：家长，03：职工）
        /// </summary>
        public string PersonType { get; set; }

        /// <summary>
        /// 人员名称
        /// </summary>
        public string PersonName { get; set; }
        /// <summary>
        /// 平台人员ID
        /// </summary>
        public int PersonId { get; set; }
        /// <summary>
        /// 开始时间（格式：yyyy-MM-ddTHH:mm:ss）
        /// </summary>
        public string BeginTime { get; set; }
        /// <summary>
        /// 结束时间（格式：yyyy-MM-ddTHH:mm:ss）
        /// </summary>
        public string EndTime { get; set; }

        /// <summary>
        /// 门禁Code
        /// </summary>
        [DisplayName("门禁Code")]
        public string DoorCode { get; set; }


        /// <summary>
        /// 假日组
        /// </summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];
    }

    public class LeaveResetSyncData
    {
        /// <summary>
        /// 数据ID
        /// </summary>
        public Guid Id { get; set; }
        /// <summary>
        /// 人员类型（01：学生，02：家长，03：职工）
        /// </summary>
        public string PersonType { get; set; } = "";
        /// <summary>
        /// 平台人员ID
        /// </summary>
        public int PersonId { get; set; }

        /// <summary>
        /// 门禁Code
        /// </summary>
        [DisplayName("门禁Code")]
        public string DoorCode { get; set; }


        /// <summary>
        /// 假日组
        /// </summary>
        [DisplayName("假日组")]
        public List<int> HolidayGroupCode { get; set; } = [];

        /// <summary>
        /// 人员名称
        /// </summary>
        public string PersonName { get; set; }
    }

    public class PutSyncPersonData
    {
        /// <summary>
        /// Id
        /// </summary>
        [DisplayName("Id")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public Guid? Id { get; set; }

        /// <summary>
        ///  1=待下发，2=下发失败 ，3=下发成功
        /// </summary>
        [DisplayName("状态")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public int? State { get; set; }


        /// <summary>
        /// 错误次数 超过5次不在下发
        /// </summary>
        [DisplayName("错误次数 超过5次不在下发")]
        public int ErrorNumber { get; set; }

        /// <summary>
        /// 错误信息
        /// </summary>
        [DisplayName("错误信息")]
        public string? ErrorMessage { get; set; }


        /// <summary>
        /// 下发人员信息结果
        /// </summary>
        public IssuePersonInfoResult IssuePersonInfoResult { get; set; } = new();

        /// <summary>
        /// 下发人员卡号结果
        /// </summary>

        public IssuePersonCardResult? IssuePersonCardResult { get; set; }

        /// <summary>
        /// 下发人员人脸结果
        /// </summary>

        public IssuePersonFaceResult? IssuePersonFaceResult { get; set; }


        /// <summary>
        /// 源Id
        /// </summary>
        public string SourceId_List { get; set; }    // 存 list 的 Id

        /// <summary>
        /// 源Id1
        /// </summary>
        public string SourceId_List1 { get; set; }   // 存 list1 的 Id
    }

    public class PutSyncDoorData
    {
        /// <summary>
        /// Id
        /// </summary>
        [DisplayName("Id")]
        public Guid Id { get; set; }


       

        /// <summary>
        ///  1=待下发，2=下发失败 ，3=下发成功
        /// </summary>
        public int? State { get; set; }


        /// <summary>
        /// 错误次数 超过5次不在下发
        /// </summary>
        public int? ErrorNumber { get; set; }

        /// <summary>
        /// 错误信息
        /// </summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// 错误时间
        /// </summary>
        public DateTime? ErrorTime { get; set; }

        /// <summary>
        /// 门禁操作结果
        /// </summary>
        public string OperationDoorResult { get; set; } =string.Empty;
    }

    public class PutSyncLeaveData
    {
        /// <summary>
        /// Id
        /// </summary>
        [DisplayName("Id")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public Guid? Id { get; set; }

        /// <summary>
        ///  1=待下发，2=下发失败 ，3=下发成功
        /// </summary>
        [DisplayName("状态")]
        [Required(ErrorMessage = "请输入{0}的值")]
        public int? State { get; set; }


        /// <summary>
        /// 错误次数 超过5次不在下发
        /// </summary>
        [DisplayName("错误次数 超过5次不在下发")]
        public int ErrorNumber { get; set; }

        /// <summary>
        /// 错误信息
        /// </summary>
        [DisplayName("错误信息")]
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// 错误时间
        /// </summary>
        [DisplayName("错误时间")]
        public DateTime? ErrorTime { get; set; }

    }

    public class PutDoorUpdateData
    {

        /// <summary>
        /// 成功数据ID
        /// </summary>
        [DisplayName("成功数据ID")]
        public List<int>? SuccessDataIds { get; set; }

        /// <summary>
        /// 失败数据  
        /// </summary>
        [DisplayName("失败数据")]
        public List<ErrInfo>? FailureData { get; set; }
    }

    public class ErrInfo
    {
        /// <summary>
        /// 数据ID
        /// </summary>
        public int DataId { get; set; }

        /// <summary>
        /// 错误信息
        /// </summary>
        public string? Err { get; set; }


    }

    public class OperationMachineResult
    {
        /// <summary>
        /// <summary>
        /// 操作是否成功
        /// </summary>
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 添加人员信息结果
        /// </summary>
        public IssuePersonInfoResult IssuePersonInfoResult { get; set; } = new();

        /// <summary>
        /// 添加人员卡号结果
        /// </summary>

        public IssuePersonCardResult? IssuePersonCardResult { get; set; }

        /// <summary>
        /// 添加人员人脸结果
        /// </summary>

        public IssuePersonFaceResult? IssuePersonFaceResult { get; set; }
    }

    public class IssuePersonInfoResult
    {
        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 发送给设备的请求 JSON
        /// </summary>
        public string RequestJson { get; set; } = "";

        /// <summary>
        /// 设备返回的响应 JSON
        /// </summary>
        public string ResponseJson { get; set; } = "";

        /// <summary>
        /// 错误信息（如果操作失败）
        /// </summary>
        public string? ErrorMessage { get; set; }
    }

    public class IssuePersonCardResult
    {
        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 发送给设备的请求 JSON
        /// </summary>
        public string RequestJson { get; set; } = "";

        /// <summary>
        /// 设备返回的响应 JSON
        /// </summary>
        public string ResponseJson { get; set; } = "";

        /// <summary>
        /// 错误信息（如果操作失败）
        /// </summary>
        public string? ErrorMessage { get; set; }
    }

    public class IssuePersonFaceResult
    {
        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 发送给设备的请求 JSON
        /// </summary>
        public string RequestJson { get; set; } = "";

        /// <summary>
        /// 设备返回的响应 JSON
        /// </summary>
        public string ResponseJson { get; set; } = "";

        /// <summary>
        /// 错误信息（如果操作失败）
        /// </summary>
        public string? ErrorMessage { get; set; }
    }

    public class OperationDoorResult
    {
        /// <summary>
        /// <summary>
        /// 操作是否成功
        /// </summary>
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 下发卡节假日数据结果
        /// </summary>
        public List<IssueCardHolidayGroup>? IssueCardHoliday { get; set; }

        /// <summary>
        /// 下发卡周计划数据结果
        /// </summary>
        public IssueCardDoorResult? IssueCardTemplateResult { get; set; }

        /// <summary>
        /// 下发周计划时间点数据结果
        /// </summary>
        public IssueCardDoorResult? IssueTimePeriodResult { get; set; }

    }

    public class IssueCardDoorResult
    {
        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 发送给设备的请求 XML
        /// </summary>
        public string RequestXML { get; set; } = "";

        /// <summary>
        /// 设备返回的响应 XML
        /// </summary>
        public string ResponseXML { get; set; } = "";

        /// <summary>
        /// 错误信息（如果操作失败）
        /// </summary>
        public string? ErrorMessage { get; set; }
    }

    public class IssueCardHolidayGroup
    {
        /// <summary>
        /// HolidayGroupNo   假日分组编号 
        /// </summary>
        public string HolidayGroupNo { get; set; } = "";


        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Success { get; set; } = false;

        /// <summary>
        /// 发送给设备的请求 XML
        /// </summary>
        public string RequestXML { get; set; } = "";

        /// <summary>
        /// 设备返回的响应 XML
        /// </summary>
        public string ResponseXML { get; set; } = "";

        /// <summary>
        /// 错误信息（如果操作失败）
        /// </summary>
        public string? ErrorMessage { get; set; }


        /// <summary>
        /// 下发卡假日Plan结果
        /// </summary>
        public List<IssueCardDoorResult>? IssueCardHolidayPlanResult { get; set; }
    }

}
