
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
        /// 同步门禁事件记录地址
        /// </summary>
        public string SyncAcsEventUrl        { get; set; }


        /// <summary>
        /// 图片外链根地址（ip+端口）
        /// </summary>
        public string PictureUrl { get; set; }

        /// <summary>
        /// 本机（本大华对接服务）在平台 <c>RemoteServiceConfig</c> 表里的 Id。
        /// <para>
        /// 平台调用本服务时传的 <c>serviceConfigId</c> 就是这个值。
        /// 定时任务 <c>Crontab:RemoteServiceConfig</c> 用它把「设备 → 远程主机」的绑定上报给平台。
        /// </para>
        /// </summary>
        public string RemoteServiceConfigId { get; set; }

        /// <summary>
        /// 平台的设备绑定接口（设备 SN → 远程主机），如
        /// <c>http://192.168.1.124:7845/RemoteServiceConfigMachineSn</c>。
        /// <para>留空则定时任务跳过上报。</para>
        /// </summary>
        public string RemoteServiceConfigUrl { get; set; }
    }

    
}
