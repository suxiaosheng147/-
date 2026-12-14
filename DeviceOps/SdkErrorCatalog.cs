namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// SDK 错误归一：把 <c>NETClient.GetLastError()</c> 的文本（以及常见 SDK 错误码）
    /// 映射为 <see cref="DeviceErrorCode"/>，用于决定"是否可重试"以及对外提示。
    ///
    /// <para>
    /// 大华 SDK 只返回错误串（部分带十六进制码），没有结构化错误码，
    /// 所以这里按关键字匹配；未命中的一律归 <see cref="DeviceErrorCode.Unknown"/>，
    /// 并<b>保守地按不可重试处理</b>，避免无意义重试放大设备压力。
    /// 现场遇到新错误串时可通过 <c>Dahua:DeviceOps:ErrorMap</c> 补充（P2）。
    /// </para>
    /// </summary>
    public static class SdkErrorCatalog
    {
        /// <summary>自定义映射（配置片段 → 分类），优先于内置规则。</summary>
        private static volatile Dictionary<string, DeviceErrorCode> _customMap = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>按配置加载自定义映射（启动时调用一次）。</summary>
        public static void Configure(DahuaMachineDocking.WebApi.Options.DeviceOpsOptions options)
        {
            var map = new Dictionary<string, DeviceErrorCode>(StringComparer.OrdinalIgnoreCase);

            foreach (var (keyword, value) in options.ErrorMap)
            {
                if (string.IsNullOrWhiteSpace(keyword))
                {
                    continue;
                }

                if (Enum.TryParse<DeviceErrorCode>(value, ignoreCase: true, out var code))
                {
                    map[keyword.Trim()] = code;
                }
            }

            _customMap = map;
        }

        private static readonly (DeviceErrorCode Code, string[] Keywords)[] Rules =
        {
            (DeviceErrorCode.Offline, new[]
            {
                "登录句柄失效", "设备未注册", "已下线", "连接失败", "连接已断开", "网络", "断线",
                "connection", "disconnect", "network", "socket",
            }),
            (DeviceErrorCode.Timeout, new[]
            {
                "超时", "timeout", "timed out", "等待结果超时",
            }),
            (DeviceErrorCode.Busy, new[]
            {
                "设备忙", "busy", "资源不足", "队列已满", "too many",
            }),
            (DeviceErrorCode.NotSupported, new[]
            {
                "不支持", "not support", "unsupported", "no capability", "能力不支持",
            }),
            (DeviceErrorCode.NotFound, new[]
            {
                "不存在", "无此", "没有找到", "未找到", "no record", "not found", "no match", "无记录",
            }),
            (DeviceErrorCode.InvalidArgument, new[]
            {
                "必填", "取值", "参数", "invalid argument", "参数错误", "格式错误",
            }),
            (DeviceErrorCode.DeviceRejected, new[]
            {
                "失败", "拒绝", "已存在", "重复", "已满", "无效", "非法", "不允许", "冲突",
                "fail", "reject", "exist", "invalid", "denied", "conflict",
            }),
        };

        /// <summary>按错误文本分类。</summary>
        public static DeviceErrorCode Classify(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return DeviceErrorCode.Unknown;
            }

            var text = message.Trim();

            // 1) 配置的自定义映射优先
            foreach (var (keyword, code) in _customMap)
            {
                if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    return code;
                }
            }

            // 2) 内置规则
            foreach (var (code, keywords) in Rules)
            {
                foreach (var keyword in keywords)
                {
                    if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    {
                        return code;
                    }
                }
            }

            return DeviceErrorCode.Unknown;
        }

        /// <summary>按错误文本判断是否可重试。</summary>
        public static bool IsRetryable(string? message)
            => Classify(message) is DeviceErrorCode.Offline or DeviceErrorCode.Timeout or DeviceErrorCode.Busy;

        /// <summary>分类的中文名（日志/接口用）。</summary>
        public static string Describe(DeviceErrorCode code) => code switch
        {
            DeviceErrorCode.None => "成功",
            DeviceErrorCode.Offline => "设备离线",
            DeviceErrorCode.Timeout => "调用超时",
            DeviceErrorCode.Busy => "设备忙",
            DeviceErrorCode.DeviceRejected => "设备拒绝",
            DeviceErrorCode.NotFound => "记录不存在",
            DeviceErrorCode.NotSupported => "设备不支持",
            DeviceErrorCode.InvalidArgument => "参数不合法",
            _ => "未知错误",
        };
    }
}
