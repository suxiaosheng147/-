using NetSDKCS;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备业务规则（纯函数）：错误码文案、人员类型前缀、有效期、星期映射、时间解析
    ///
    /// <para>
    /// 从 <c>Distribute</c>（SDK 封装层）上移到这里：只放与设备交互无关的纯规则，
    /// SDK 调用流程（先删后插重试、读-改-写、分页、结构体装配）仍留在 Distribute。
    /// </para>
    /// </summary>
    public static class DevicePolicy
    {
        /// <summary>人员默认有效期（年）</summary>
        public const int DefaultValidityYears = 30;

        /// <summary>
        /// 平台人员类型（01/02/03）→ 设备侧用户 ID 前缀（10/20/30），未知类型返回空串
        /// </summary>
        public static string TryToDeviceUserPrefix(string? personType) => personType?.Trim() switch
        {
            "01" => "10",
            "02" => "20",
            "03" => "30",
            _ => string.Empty,
        };

        /// <summary>设备失败码 → 中文文案（与历史日志文案逐字一致）</summary>
        public static string DescribeFailCode(EM_FAILCODE em)
        {
            string failMsg = "";
            switch (em)
            {
                case EM_FAILCODE.NOERROR:
                    break;
                case EM_FAILCODE.UNKNOWN:
                    failMsg = "UNKNOWN(未知错误)";
                    break;
                case EM_FAILCODE.INVALID_PARAM:
                    failMsg = "INVALID_PARAM(参数错误)";
                    break;
                case EM_FAILCODE.INVALID_PASSWORD:
                    failMsg = "INVALID_PASSWORD(无效密码)";
                    break;
                case EM_FAILCODE.INVALID_FP:
                    failMsg = "INVALID_FP(无效指纹数据)";
                    break;
                case EM_FAILCODE.INVALID_FACE:
                    failMsg = "INVALID_FACE(无效人脸数据)";
                    break;
                case EM_FAILCODE.INVALID_CARD:
                    failMsg = "INVALID_CARD(无效卡数据)";
                    break;
                case EM_FAILCODE.INVALID_USER:
                    failMsg = "INVALID_USER(无效人数据)";
                    break;
                case EM_FAILCODE.FAILED_GET_SUBSERVICE:
                    failMsg = "FAILED_GET_SUBSERVICE(能力集子服务获取失败)";
                    break;
                case EM_FAILCODE.FAILED_GET_METHOD:
                    failMsg = "FAILED_GET_METHOD(获取组件的方法集失败)";
                    break;
                case EM_FAILCODE.FAILED_GET_SUBCAPS:
                    failMsg = "FAILED_GET_SUBCAPS(获取资源实体能力集失败)";
                    break;
                case EM_FAILCODE.ERROR_INSERT_LIMIT:
                    failMsg = "ERROR_INSERT_LIMIT(已达插入上限)";
                    break;
                case EM_FAILCODE.ERROR_MAX_INSERT_RATE:
                    failMsg = "ERROR_MAX_INSERT_RATE(已达最大插入速度)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_FP:
                    failMsg = "FAILED_ERASE_FP(清除指纹数据失败)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_FACE:
                    failMsg = "FAILED_ERASE_FACE(清除人脸数据失败)";
                    break;
                case EM_FAILCODE.FAILED_ERASE_CARD:
                    failMsg = "FAILED_ERASE_CARD(清除卡数据失败)";
                    break;
                case EM_FAILCODE.NO_RECORD:
                    failMsg = "NO_RECORD(没有记录)";
                    break;
                case EM_FAILCODE.NOMORE_RECORD:
                    failMsg = "NOMORE_RECORD(查找到最后，没有更多记录)";
                    break;
                case EM_FAILCODE.RECORD_ALREADY_EXISTS:
                    failMsg = "RECORD_ALREADY_EXISTS(下发卡或指纹时，数据重复)";
                    break;
                case EM_FAILCODE.MAX_FP_PERUSER:
                    failMsg = "MAX_FP_PERUSER(超过个人最大指纹记录数)";
                    break;
                case EM_FAILCODE.MAX_CARD_PERUSER:
                    failMsg = "MAX_CARD_PERUSER(超过个人最大卡片记录数)";
                    break;
                case EM_FAILCODE.EXCEED_MAX_PHOTOSIZE:
                    failMsg = "EXCEED_MAX_PHOTOSIZE(超出最大照片大小)";
                    break;
                case EM_FAILCODE.INVALID_USERID:
                    failMsg = "INVALID_USERID(用户ID无效(未找到客户))";
                    break;
                case EM_FAILCODE.EXTRACTFEATURE_FAIL:
                    failMsg = "EXTRACTFEATURE_FAIL(提取人脸特征失败)";
                    break;
                case EM_FAILCODE.PHOTO_EXIST:
                    failMsg = "PHOTO_EXIST(人脸照片已存在)";
                    break;
                case EM_FAILCODE.PHOTO_OVERFLOW:
                    failMsg = "PHOTO_OVERFLOW(超出最大人脸照片数)";
                    break;
                case EM_FAILCODE.INVALID_PHOTO_FORMAT:
                    failMsg = "INVALID_PHOTO_FORMAT(照片格式无效)";
                    break;
                case EM_FAILCODE.EXCEED_ADMINISTRATOR_LIMIT:
                    failMsg = "EXCEED_ADMINISTRATOR_LIMIT(超出管理员人数限制)";
                    break;
                default:
                    failMsg = "UNKNOWN(未知错误)";
                    break;
            }
            return failMsg;
        }

        /// <summary>
        /// 设备星期下标（0=星期天，1=星期一 … 6=星期六）→ 平台口径 Week 值（0=星期一 … 6=星期天）
        /// </summary>
        public static int ToDeviceWeekCode(int week)
        {
            return week switch
            {
                0 => 6, // 星期天
                1 => 0, // 星期一
                2 => 1, // 星期二
                3 => 2, // 星期三
                4 => 3, // 星期四
                5 => 4, // 星期五
                6 => 5, // 星期六
                _ => week
            };
        }

        /// <summary>星期序号（0=星期天，1=星期一 … 6=星期六）→ 中文名称</summary>
        public static string ToWeekName(int week)
        {
            return week switch
            {
                0 => "星期天",
                1 => "星期一",
                2 => "星期二",
                3 => "星期三",
                4 => "星期四",
                5 => "星期五",
                6 => "星期六",
                _ => string.Empty
            };
        }

        /// <summary>把“HH:mm”起止时间解析为设备时间段（空值返回全 0）</summary>
        public static Time ReadTime(string fromTime, string toTime)
        {
            var result = new Time();
            if (!string.IsNullOrEmpty(fromTime) && !string.IsNullOrEmpty(toTime))
            {
                var fromTime1 = fromTime.Split(':').Select(w => int.Parse(w)).ToArray();
                var toTime1 = toTime.Split(':').Select(w => int.Parse(w)).ToArray();
                result.startHour = fromTime1[0];
                result.startMin = fromTime1[1];
                result.endHour = toTime1[0];
                result.endMin = toTime1[1];
            }
            return result;
        }

        /// <summary>
        /// 解析 HH:mm:ss / HH:mm 形式的时间（严格校验时分秒范围）
        /// </summary>
        public static bool TryParseTime(string? text, out int hour, out int minute, out int second)
        {
            hour = minute = second = 0;

            if (string.IsNullOrWhiteSpace(text))
                return false;

            string[] parts = text.Trim().Split(':');
            if (parts.Length < 2 || parts.Length > 3)
                return false;

            if (!int.TryParse(parts[0], out hour) || !int.TryParse(parts[1], out minute))
                return false;

            if (parts.Length == 3 && !int.TryParse(parts[2], out second))
                return false;

            return hour is >= 0 and <= 23
                && minute is >= 0 and <= 59
                && second is >= 0 and <= 59;
        }

        /// <summary>
        /// 解析“时:分”或“时:分:秒”格式时间（宽松：不校验范围、允许更多分段，保持既有行为）
        /// </summary>
        public static bool TryParseTimeLoose(string value, out int hour, out int min, out int sec)
        {
            hour = 0;
            min = 0;
            sec = 0;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var parts = value.Split(':');
            if (parts.Length < 2
                || !int.TryParse(parts[0], out hour)
                || !int.TryParse(parts[1], out min))
            {
                return false;
            }

            if (parts.Length > 2)
            {
                int.TryParse(parts[2], out sec);
            }
            return true;
        }

        /// <summary>时分秒 → HH:mm:ss 文本</summary>
        public static string ToTimeString(int hour, int minute, int second)
            => $"{hour:D2}:{minute:D2}:{second:D2}";
    }
}
