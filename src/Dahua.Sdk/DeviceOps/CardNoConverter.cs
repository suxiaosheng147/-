using System.Globalization;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 卡号转换：平台十进制卡号 ↔ 设备侧 8 字节反序 16 进制卡号。
    /// 算法与下发路径（SetPersonCard.Add）保持一致，查看接口必须用同一套转换才能查到卡。
    /// </summary>
    public static class CardNoConverter
    {
        /// <summary>
        /// 平台十进制卡号 → 设备卡号。
        /// 例：123456 → 0001E240 → 分组 [00,01,E2,40] 反序 → 40E20100
        /// </summary>
        public static string ToDeviceCardNo(string cardId)
        {
            var c = long.Parse(cardId, CultureInfo.InvariantCulture);
            string hex8 = c.ToString("X8");

            var groups = new List<string>();
            for (int i = 0; i < hex8.Length; i += 2)
            {
                groups.Add(hex8.Substring(i, 2));
            }
            groups.Reverse();

            return string.Concat(groups);
        }

        /// <summary>
        /// 设备卡号 → 平台十进制卡号；无法反推时返回 null。
        /// </summary>
        public static string? ToPlatformCardNo(string? deviceCardNo)
        {
            if (string.IsNullOrWhiteSpace(deviceCardNo))
                return null;

            string text = deviceCardNo.Trim();
            if (text.Length == 0 || text.Length % 2 != 0)
                return null;

            var groups = new List<string>();
            for (int i = 0; i < text.Length; i += 2)
            {
                groups.Add(text.Substring(i, 2));
            }
            groups.Reverse();

            string hex = string.Concat(groups);
            return long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
                ? value.ToString(CultureInfo.InvariantCulture)
                : null;
        }
    }
}
