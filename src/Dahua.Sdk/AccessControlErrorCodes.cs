namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 门禁开门操作码（<c>NET_DEV_EVENT_ACCESS_CTL_INFO.nErrorCode</c>，配合 <c>bStatus</c> 使用）
    ///
    /// <para>
    /// 用于把失败原因写进事件报文（<c>ExtEventErrorCode</c> / <c>ExtEventErrorMessage</c>）与日志；
    /// 码值定义沿用设备 SDK 注释，<c>0x00</c> 表示没有错误（成功），此时报文里不输出这两个字段
    /// </para>
    /// </summary>
    public static class AccessControlErrorCodes
    {
        /// <summary>开门操作码 → 中文说明</summary>
        private static readonly Dictionary<int, string> Descriptions = new()
        {
            [0x10] = "未授权",
            [0x11] = "卡挂失或注销",
            [0x12] = "没有该门权限",
            [0x13] = "开门模式错误",
            [0x14] = "有效期错误",
            [0x15] = "防反潜模式",
            [0x16] = "胁迫报警未打开",
            [0x17] = "门常闭状态",
            [0x18] = "AB互锁状态",
            [0x19] = "巡逻卡",
            [0x1A] = "设备处于闯入报警状态",
            [0x20] = "时间段错误",
            [0x21] = "假期内开门时间段错误",
            [0x23] = "卡逾期",
            [0x30] = "需要先验证有首卡权限的卡片",
            [0x40] = "卡片正确，输入密码错误",
            [0x41] = "卡片正确，输入密码超时",
            [0x42] = "卡片正确，输入指纹错误",
            [0x43] = "卡片正确，输入指纹超时",
            [0x44] = "指纹正确，输入密码错误",
            [0x45] = "指纹正确，输入密码超时",
            [0x50] = "组合开门顺序错误",
            [0x51] = "组合开门需要继续验证",
            [0x60] = "验证通过，控制台未授权",
            [0x61] = "卡片正确，人脸错误",
            [0x62] = "卡片正确，人脸超时",
            [0x63] = "重复进入",
            [0x64] = "未授权，需要后端平台识别",
            [0x65] = "体温过高",
            [0x66] = "未戴口罩",
            [0x67] = "健康码获取失败",
            [0x68] = "黄码禁止通行",
            [0x69] = "红码禁止通行",
            [0x6A] = "健康码无效",
            [0x6B] = "绿码验证通过",
            [0x6E] = "绿码，行程码非绿码",
            [0x70] = "获取健康码信息",
            [0x71] = "校验证件信息（平台下发对应证号的校验结果）",
            [0xA8] = "未佩戴安全帽",
            [0xB1] = "授权信息不足，待补充",
        };

        /// <summary>取错误码的中文说明；<c>0</c>（没有错误）返回 null，未知码返回带码值的说明</summary>
        public static string? Describe(int errorCode)
        {
            if (errorCode == 0)
            {
                return null;
            }

            return Descriptions.TryGetValue(errorCode, out var text)
                ? text
                : $"未知开门操作码 0x{errorCode:X2}";
        }

        /// <summary>日志用的"码 + 说明"文本</summary>
        public static string Format(int errorCode)
            => errorCode == 0 ? "0x00 没有错误" : $"0x{errorCode:X2} {Describe(errorCode)}";

        /// <summary>开门操作码码表快照（字典接口用）</summary>
        public static object Snapshot() => Descriptions
            .OrderBy(pair => pair.Key)
            .Select(pair => new { code = pair.Key, name = $"0x{pair.Key:X2} {pair.Value}" })
            .ToList();
    }
}
