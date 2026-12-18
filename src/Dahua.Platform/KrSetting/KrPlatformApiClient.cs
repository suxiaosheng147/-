namespace DahuaMachineDocking.WebApi.Services.Platform.KrSetting
{
    /// <summary>
    /// KR 平台 HTTP 客户端：token 生成、URL 拼接与带重试请求（仅 KrSetting 适配器内部使用）
    /// </summary>
    public sealed class KrPlatformApiClient
    {
        private readonly KrSettingOptions _options;

        public KrPlatformApiClient(KrSettingOptions options)
        {
            _options = options;
        }

        /// <summary>生成平台 access_token（nonce/timestamp/sign 串）</summary>
        public string CreateToken() => Common.SetToken(_options.WebCheckCode1 ?? string.Empty);

        /// <summary>
        /// 带重试的 GET
        /// <para>恢复原实现：不向下透传取消令牌（停止信号不中断进行中的 HTTP 与回执）</para>
        /// </summary>
        public Task<string> GetAsync(string url, CancellationToken cancellationToken = default)
            => HttpHelper.GetWithRetryAsync(url, CreateToken());

        /// <summary>带重试的 PUT（JSON 请求体，不透传取消令牌，同 GET）</summary>
        public Task<string> PutAsync(
            string url, object? body, CancellationToken cancellationToken = default)
            => HttpHelper.PutWithRetryAsync(url, body, CreateToken());

        /// <summary>带重试的 POST（JSON 请求体，不透传取消令牌，同 GET）</summary>
        public Task<string> PostAsync(
            string url, object? body, int maxRetryAttempts = 3, CancellationToken cancellationToken = default)
            => HttpHelper.PostWithRetryAsync(
                url, body, CreateToken(), maxRetryAttempts: maxRetryAttempts);

        /// <summary>拼接 ?MachineSn=...&amp;PageSize=... 查询串</summary>
        public string GetUrl(string address, string machineSn, int pageSize = 0)
            => Common.GetUrl(address, machineSn, pageSize);

        /// <summary>拼接结果回执查询串（DataId 逗号列表 + DataType）</summary>
        public string GetReturnUrl(string address, string machineSn, string? dataId, int dataType)
            => Common.GetReturnUrl(address, machineSn, dataId, dataType);
    }
}
