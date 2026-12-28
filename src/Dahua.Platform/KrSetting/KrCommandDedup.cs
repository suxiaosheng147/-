using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DahuaMachineDocking.Platform.KrSetting
{
    /// <summary>
    /// KrSetting 平台命令的<b>在途去重指纹</b>。
    /// <para>
    /// 平台是"未回执就重复下发"的模型：同一条记录在回执发出之前，每轮同步都会被原样再拉一遍。
    /// 队列模式下入队与回执都是异步滞后的，因此需要给命令算稳定指纹，
    /// 与 KR 回执库中"未回执完"的登记比对，命中即跳过入队。
    /// </para>
    /// <para>
    /// 指纹带<b>操作类型</b>（不让同一个人的"删除"被"新增"吞掉）和<b>平台定位字段</b>
    /// （平台数据真的变了就换指纹）；定位字段不足时返回 <c>null</c> 表示不去重
    /// （宁可重复也不丢数据）。
    /// </para>
    /// </summary>
    public static class KrCommandDedup
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        /// <summary>人员命令指纹：认证口径 | 操作 | 类别 | 人员 ID | 平台键 | 卡号 | 人脸 URL | 命令哈希。</summary>
        public static string? BuildPersonFingerprint(PersonSyncCommand? command)
        {
            if (command is null || command.PersonId <= 0)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(command.PlatformKey))
            {
                return null;
            }

            return string.Join('|',
                "person",
                command.AuthRuleProfile ? "auth" : "normal",
                ((int)command.Operation).ToString(CultureInfo.InvariantCulture),
                command.RawMethod.ToString(CultureInfo.InvariantCulture),
                command.PersonType,
                command.PersonId.ToString(CultureInfo.InvariantCulture),
                command.PlatformKey.Trim(),
                command.Operation == PersonSyncOperation.Delete ? "-" : OrDash(HashJson(command)),
                OrDash(command.CardId),
                OrDash(command.PhotoUrl));
        }

        /// <summary>门禁命令指纹：认证口径 | 操作 | 平台键 | 组号 | 命令哈希。</summary>
        public static string? BuildDoorFingerprint(DoorSyncCommand? command)
        {
            if (command is null || string.IsNullOrWhiteSpace(command.PlatformKey))
            {
                return null;
            }

            return string.Join('|',
                "door",
                command.AuthRuleProfile ? "auth" : "normal",
                command.Operation.ToString(CultureInfo.InvariantCulture),
                command.PlatformKey.Trim(),
                command.GroupCode.ToString(CultureInfo.InvariantCulture),
                OrDash(HashJson(command)));
        }

        /// <summary>请假 / 请假恢复命令指纹：认证口径 | 类型 | 平台键 | 人员 ID | 起止时间 | 模板号。</summary>
        public static string? BuildLeaveFingerprint(LeaveSyncCommand? command)
        {
            if (command is null || string.IsNullOrWhiteSpace(command.PlatformKey) || command.PersonId <= 0)
            {
                return null;
            }

            return string.Join('|',
                "leave",
                command.AuthRuleProfile ? "auth" : "normal",
                command.Reset ? "reset" : "sync",
                command.PlatformKey.Trim(),
                command.PersonId.ToString(CultureInfo.InvariantCulture),
                OrDash(command.BeginTime),
                OrDash(command.EndTime),
                OrDash(command.PlanTemplateNo),
                command.ValidEnable ? "1" : "0");
        }

        /// <summary>把命令指纹与设备 SN 绑定成固定长度的去重键（SHA256 十六进制，64 字符）。</summary>
        public static string? WithDevice(string deviceSn, string? fingerprint)
        {
            if (string.IsNullOrWhiteSpace(fingerprint) || string.IsNullOrWhiteSpace(deviceSn))
            {
                return null;
            }

            var input = $"{deviceSn.Trim()}|{fingerprint}";
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        /// <summary>命令内容的短哈希（SHA256 前 16 位十六进制），用于识别平台数据实际变更。</summary>
        private static string HashJson(object command)
        {
            try
            {
                var json = JsonSerializer.Serialize(command, JsonOptions);
                var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
                return Convert.ToHexString(bytes, 0, 8);
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static string OrDash(string? value)
            => string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();
    }
}
