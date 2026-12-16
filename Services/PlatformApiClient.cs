/// <summary>
/// 平台接口调用门面：统一 access_token 生成与带重试的 HTTP 调用入口。
///
/// <para>
/// 原来各定时任务 / 回执任务各自重复
/// <c>Common.SetToken(...)</c> + <c>HttpHelper.XxxWithRetryAsync(...)</c> 这一组合；
/// 这里收敛为一处，便于以后统一调整重试 / 超时 / 日志策略，而调用方无需改动业务语义。
/// 底层仍委托给原有的 <see cref="Common"/> 与 <see cref="HttpHelper"/>，行为保持一致。
/// </para>
/// </summary>
public static class PlatformApiClient
{
    /// <summary>按 WebCheckCode 解密值生成平台接口 access_token（nonce/timestamp/sign 串）。</summary>
    public static string CreateToken(string webCheckCode1)
        => Common.SetToken(webCheckCode1);

    /// <summary>带重试的 GET。</summary>
    public static Task<string> GetAsync(
        string url,
        string authorizationToken,
        int maxRetryAttempts = 3,
        int baseDelayMs = 1000,
        CancellationToken cancellationToken = default)
        => HttpHelper.GetWithRetryAsync(url, authorizationToken, maxRetryAttempts, baseDelayMs, cancellationToken);

    /// <summary>带重试的 PUT（JSON 请求体）。</summary>
    public static Task<string> PutAsync(
        string url,
        object? body,
        string authorizationToken,
        int maxRetryAttempts = 3,
        int baseDelayMs = 1000,
        CancellationToken cancellationToken = default)
        => HttpHelper.PutWithRetryAsync(url, body, authorizationToken, maxRetryAttempts, baseDelayMs, cancellationToken);

    /// <summary>带重试的 POST（JSON 请求体）。</summary>
    public static Task<string> PostAsync(
        string url,
        object? body,
        string authorizationToken,
        int maxRetryAttempts = 3,
        int baseDelayMs = 1000,
        CancellationToken cancellationToken = default)
        => HttpHelper.PostWithRetryAsync(url, body, authorizationToken, maxRetryAttempts, baseDelayMs, cancellationToken);
}
