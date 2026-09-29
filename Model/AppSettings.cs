
using System.Diagnostics.SymbolStore;

namespace ISUPSDK.NETCore.Model
{
    /// <summary>
    /// 基础配置
    /// </summary>
    public class Settings
    {
        /// <summary>
        /// 本机IP地址
        /// </summary>
        public string ServerAddress { get; set; }

        /// <summary>
        /// 本机IP地址
        /// </summary>
        public string ServerAddressOutIP { get; set; }


        /// <summary>
        /// 本机公网IP地址
        /// </summary>
        public string ServerAddressOut { get; set; }

        /// <summary>
        /// 图片储存地址，完整路径,不能存在中文
        /// </summary>
        public string PicturePath { get; set; }


       
        /// <summary>
        /// 注册服务器UDP端口
        /// </summary>
        public int InitPort { get; set; }

        /// <summary>
        /// 每次下发获取记录数
        /// </summary>
        public int RecordNumber { get; set; }

        /// <summary>
        /// 线程休眠时间
        /// </summary>
        public int SleepTime { get; set; }

      

       


        /// <summary>
        /// 获取门禁信息
        /// </summary>
        public string DoorUpdateDataUrl { get; set; }


        /// <summary>
        /// 获取待更信息
        /// </summary>
        public string UpdateInfoUrl { get; set; }

        /// <summary>
        /// 学生待更信息
        /// </summary>
        public string StudentUpdateDataUrl { get; set; }


        /// <summary>
        /// 亲属待更信息
        /// </summary>
        public string ParentUpdateDataUrl { get; set; }

        /// <summary>
        /// 职工待更信息
        /// </summary>
        public string StaffUpdateDataUrl { get; set; }

        /// <summary>
        /// 初始化待更信息
        /// </summary>
        public string ReturnInitUrl { get; set; }

        /// <summary>
        /// 返回下发成功信息给平台接口
        /// </summary>
        public string ReturnDataUrl { get; set; }

        /// <summary>
        /// 返回下发失败信息给平台接口
        /// </summary>
        public string ReturnErrorUrl { get; set; }

        /// <summary>
        /// 获取机器ID
        /// </summary>
        public string GetMachineIdUrl { get; set; }

        /// <summary>
        /// 更新HKLoginId
        /// </summary>
        public string UpdateHKLoginIdUrl { get; set; }


     


        /// <summary>
        /// 获取请假同步数据
        /// </summary>
        public string LeaveSyncDatas { get; set; }

        /// <summary>
        /// 获取请假恢复同步数据
        /// </summary>
        public string LeaveResetSyncDatas { get; set; }

        /// <summary>
        /// 返回请假同步成功数据
        /// </summary>
        public string UpdateLeave { get; set; }

        /// <summary>
        /// 返回请假恢复同步成功数据
        /// </summary>
        public string UpdateReset { get; set; }

        /// <summary>
        /// WebCheckCode
        /// </summary>
        public string? WebCheckCode { get; set; }


        /// <summary>
        /// WebCheckCode 解密出来的
        /// </summary>
        public string WebCheckCode1 { get; set; }


        /// <summary>
        /// WebCheckCode 的 DES 解密密钥
        /// </summary>
        public string? WebCheckCodeKey { get; set; }


        /// <summary>
        /// 设备登录用户名
        /// </summary>
        public string? DeviceUserName { get; set; }


        /// <summary>
        /// 设备登录密码
        /// </summary>
        public string? DevicePassword { get; set; }


        /// <summary>
        /// 设备管理员ID（全量初始化时使用）
        /// </summary>
        public string? DeviceAdminId { get; set; }


        /// <summary>
        /// 设备管理员名称（全量初始化时使用）
        /// </summary>
        public string? DeviceAdminName { get; set; }


        /// <summary>
        /// 设备管理员密码（全量初始化时使用）
        /// </summary>
        public string? DeviceAdminPwd { get; set; }


        /// <summary>
        /// NTP 服务器地址（定时对时使用）
        /// </summary>
        public string? NtpServer { get; set; }







        /// <summary>
        /// 同步门禁数据（认证规则）
        /// </summary>
        public string SyncDoorData { get; set; }

        /// <summary>
        /// 同步人员数据（认证规则）
        /// </summary>
        public string SyncPersonData { get; set; }

        /// <summary>
        /// 修改信息数据
        /// </summary>
        public string PutInfoData { get; set; }

        /// <summary>
        /// 是否认证规则绑定机器
        /// </summary>
        public string IsAuthRuleBindMachine { get; set; }


        /// <summary>
        /// 获取请假同步数据（认证规则）
        /// </summary>
        public string AuthRuleLeaveSyncDatasUrl { get; set; }

        /// <summary>
        /// 获取请假恢复同步数据（认证规则）
        /// </summary>
        public string AuthRuleLeaveResetSyncDatasUrl { get; set; }


        /// <summary>
        /// 更新请假
        /// </summary>
        public string AuthRuleUpdateLeaveUrl { get; set; }







        /// <summary>
        /// 最大总线程休眠时间
        /// </summary>
        public int MaxTotalSleepTime { get; set; }

        /// <summary>
        /// 最小总线程休眠时间
        /// </summary>
        public int MinTotalSleepTime { get; set; }

      
        /// <summary>
        /// api线程休眠时间
        /// </summary>
        public int ApiSleepTime { get; set; }


        /// <summary>
        /// 
        /// </summary>
        public string SyncAcsEventUrl        { get; set; }


        /// <summary>
        /// 
        /// </summary>
        public int PushAccessType { get; set; } = 0;

        /// <summary>
        /// 
        /// </summary>
        public string MonitorEventURL { get; set; }

        /// <summary>
        /// 
        /// </summary>
        public string AcsPicture { get; set; }


        /// <summary>
        /// 
        /// </summary>
        public string PushAcsPicture { get; set; }


        /// <summary>
        /// 
        /// </summary>
        public string PictureUrl { get; set; }
    }

    
}
