namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 跨域配置（配置节 <c>Dahua:Cors</c>）。
    ///
    /// 默认<b>关闭</b>：现有对接方都是服务端调用，不需要 CORS；
    /// 需要给浏览器端（例如后续的事件查询页面）直连时再打开。
    /// </summary>
    public sealed class DahuaCorsOptions
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "Dahua:Cors";

        /// <summary>CORS 策略名。</summary>
        public const string PolicyName = "DahuaCors";

        /// <summary>是否启用跨域。</summary>
        public bool Enabled { get; set; }

        /// <summary>允许的来源；包含 <c>*</c> 表示不限制。</summary>
        public List<string> AllowedOrigins { get; set; } = new() { "*" };

        /// <summary>允许的方法；包含 <c>*</c> 表示不限制。</summary>
        public List<string> AllowedMethods { get; set; } = new() { "*" };

        /// <summary>允许的请求头；包含 <c>*</c> 表示不限制。</summary>
        public List<string> AllowedHeaders { get; set; } = new() { "*" };

        /// <summary>暴露给浏览器的响应头。</summary>
        public List<string> ExposedHeaders { get; set; } = new();

        /// <summary>是否允许携带凭据（Cookie）。</summary>
        public bool AllowCredentials { get; set; }

        /// <summary>预检缓存时间（秒）。</summary>
        public int MaxAgeSeconds { get; set; } = 600;

        /// <summary>是否允许任意来源。</summary>
        public bool AllowsAnyOrigin => AllowedOrigins.Exists(o => o == "*");

        /// <summary>是否允许任意方法。</summary>
        public bool AllowsAnyMethod => AllowedMethods.Exists(m => m == "*");

        /// <summary>是否允许任意请求头。</summary>
        public bool AllowsAnyHeader => AllowedHeaders.Exists(h => h == "*");

        /// <summary>
        /// 解析是否允许携带凭据：浏览器规范不允许 <c>AllowAnyOrigin + AllowCredentials</c> 同时成立，
        /// 冲突时按"不带凭据"处理并给出告警文本。
        /// </summary>
        public bool ResolveAllowCredentials(out string? warning)
        {
            warning = null;

            if (AllowCredentials && AllowsAnyOrigin)
            {
                warning = "CORS 配置冲突：AllowedOrigins 为 * 时不能 AllowCredentials，已按不携带凭据处理。";
                return false;
            }

            return AllowCredentials;
        }
    }
}
