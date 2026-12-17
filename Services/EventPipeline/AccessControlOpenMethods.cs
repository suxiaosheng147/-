namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>开门方式大类（由设备 <c>emOpenMethod</c> 归并）</summary>
    public enum AccessControlMethodKind
    {
        /// <summary>未知</summary>
        Unknown,

        /// <summary>人脸</summary>
        Face,

        /// <summary>刷卡</summary>
        Card,

        /// <summary>密码</summary>
        Password,

        /// <summary>指纹</summary>
        Fingerprint,

        /// <summary>二维码</summary>
        QrCode,

        /// <summary>远程开门</summary>
        Remote,

        /// <summary>按钮开门</summary>
        Button,

        /// <summary>其它（多人、钥匙、蓝牙等）</summary>
        Other,
    }

    /// <summary>
    /// 门禁开门方式（<c>NET_DEV_EVENT_ACCESS_CTL_INFO.emOpenMethod</c>，
    /// 枚举 <c>EM_ACCESS_DOOROPEN_METHOD</c>）
    ///
    /// <para>
    /// 认证方式只能从该枚举取：
    /// 平台报文里的 <c>VerifyMode</c> / 次类型都按它推导，失败原因另由
    /// <c>bStatus</c> + <see cref="AccessControlErrorCodes"/> 表达
    /// </para>
    /// </summary>
    public static class AccessControlOpenMethods
    {
        /// <summary>开门方式 → 中文名（码值取自设备 SDK 枚举 <c>EM_ACCESS_DOOROPEN_METHOD</c>）</summary>
        private static readonly Dictionary<int, string> Descriptions = new()
        {
            [0] = "未知",
            [1] = "密码开门",
            [2] = "刷卡开门",
            [3] = "卡+密码（先卡）",
            [4] = "密码+卡（先密码）",
            [5] = "远程开门",
            [6] = "按钮开门",
            [7] = "指纹开门",
            [8] = "密码+卡+指纹",
            [9] = "密码+卡（组合）",
            [10] = "密码+指纹",
            [11] = "卡+指纹",
            [12] = "多人开门",
            [13] = "钥匙开门",
            [14] = "胁迫密码开门",
            [15] = "二维码开门",
            [16] = "人脸识别开门",
            [18] = "人脸+身份证",
            [19] = "人脸+身份证+人证比对",
            [20] = "蓝牙开门",
            [21] = "自定义密码开门",
            [22] = "用户ID+密码",
            [23] = "人脸+密码",
            [24] = "指纹+密码",
            [25] = "指纹+人脸",
            [26] = "卡+人脸",
            [27] = "人脸或密码",
            [28] = "指纹或密码",
            [29] = "指纹或人脸",
            [30] = "刷卡或人脸",
            [31] = "刷卡或指纹",
            [32] = "指纹+人脸+密码",
            [33] = "刷卡+人脸+密码",
            [34] = "刷卡+指纹+密码",
            [35] = "卡+密码+人脸",
            [36] = "指纹或人脸或密码",
            [37] = "卡或人脸或密码",
            [38] = "卡或指纹或人脸",
            [39] = "卡+指纹+人脸+密码",
            [40] = "卡或指纹或人脸或密码",
            [41] = "（证+人证比对）或刷卡或人脸",
            [42] = "人证比对或刷卡或人脸",
            [43] = "DTMF开锁",
            [44] = "远程二维码开门",
            [45] = "远程人脸开门",
            [46] = "人证比对开门",
            [47] = "临时密码开门",
            [48] = "健康码开门",
            [49] = "虹膜开锁",
            [50] = "虹膜+密码",
            [51] = "人脸+虹膜",
            [52] = "卡+虹膜",
            [53] = "虹膜或密码",
            [54] = "人脸或虹膜",
            [55] = "卡或虹膜",
            [56] = "人脸+虹膜+密码",
            [57] = "卡+人脸+虹膜",
            [58] = "卡+虹膜+密码",
            [59] = "人脸或虹膜或密码",
            [60] = "卡或人脸或虹膜",
            [61] = "卡或虹膜或密码",
            [62] = "卡+人脸+虹膜+密码",
            [63] = "卡或人脸或虹膜或密码",
        };

        /// <summary>取开门方式中文名；未知码返回带码值的说明，<c>0</c> 表示设备未上报</summary>
        public static string? Describe(int openMethod)
            => openMethod == 0
                ? null
                : Descriptions.TryGetValue(openMethod, out var text)
                    ? text
                    : $"未知开门方式 0x{openMethod:X2}";

        /// <summary>归并成大类（含人脸的组合方式按人脸优先，码值取自 EM_ACCESS_DOOROPEN_METHOD）</summary>
        public static AccessControlMethodKind Classify(int openMethod) => openMethod switch
        {
            // 人脸：纯人脸、人证、以及任何含人脸的组合（含"或人脸"）
            16 or 18 or 19 or 23 or 25 or 26 or 27 or 29 or 30 or 32 or 33 or 35 or
            36 or 37 or 38 or 39 or 40 or 41 or 42 or 45 or 51 or 54 or 56 or 57 or
            59 or 60 or 62 or 63 => AccessControlMethodKind.Face,

            // 刷卡：纯卡、先卡、卡+指纹、卡+密码的人脸之外组合
            2 or 3 or 11 or 31 => AccessControlMethodKind.Card,

            // 密码：纯密码、先密码、密码组合、胁迫密码、自定义密码、用户ID+密码、临时密码、虹膜或密码
            1 or 4 or 8 or 9 or 10 or 14 or 21 or 22 or 24 or 28 or 47 or 53 or 61 => AccessControlMethodKind.Password,

            // 指纹 / 二维码 / 远程 / 按钮 / 虹膜单独开门
            7 or 24 or 32 => AccessControlMethodKind.Fingerprint,
            15 or 44 => AccessControlMethodKind.QrCode,
            5 or 43 => AccessControlMethodKind.Remote,
            6 => AccessControlMethodKind.Button,
            49 or 50 or 52 or 55 or 58 => AccessControlMethodKind.Other,
            _ => AccessControlMethodKind.Other,
        };

        /// <summary>是否人脸类开门方式</summary>
        public static bool IsFace(int openMethod)
            => Classify(openMethod) == AccessControlMethodKind.Face;

        /// <summary>取品类 → 报文 <c>VerifyMode</c> 取值（取不到时返回 null）</summary>
        public static string? ToVerifyMode(int openMethod)
            => Classify(openMethod) switch
            {
                AccessControlMethodKind.Face => "face",
                AccessControlMethodKind.Card => "card",
                AccessControlMethodKind.Password => "password",
                AccessControlMethodKind.Fingerprint => "fingerprint",
                AccessControlMethodKind.QrCode => "qrcode",
                AccessControlMethodKind.Remote => "remote",
                AccessControlMethodKind.Button => "button",
                _ => null,
            };

        /// <summary>开门方式码表快照（字典接口用）</summary>
        public static object Snapshot() => Descriptions
            .OrderBy(pair => pair.Key)
            .Select(pair => new { code = pair.Key, name = pair.Value })
            .ToList();
    }
}
