using Newtonsoft.Json;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace DahuaMachineDocking.Sdk.Method
{

/// <summary>
/// .NET Core 控制台专用 HTTP 请求工具类（线程安全、支持取消、指数退避重试）
/// </summary>
public static class HttpHelper
{
    private static readonly HttpClient _httpClient;
    private static readonly Random _random = new Random();

    static HttpHelper()
    {
        // 推荐使用 SocketsHttpHandler 进行更细粒度配置（.NET Core 2.1+）
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5), // 连接池生命周期
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            MaxConnectionsPerServer = 20, // 根据需要调整
        };

        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30) // 默认超时
        };

        // 可选：设置全局 TLS 协议（.NET Core 默认已启用 TLS 1.2+，一般无需手动设置）
        // ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
    }

    #region 基础请求方法（抛出异常，不吞错）

    /// <summary>
    /// 异步 GET 请求（直接抛出异常）
    /// </summary>
    private static async Task<string> GetAsync(
        string url,
        string? authorizationToken = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("URL cannot be empty", nameof(url));

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        SetAuthorizationHeader(request, authorizationToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode(); // 非 2xx 会抛出 HttpRequestException
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>
    /// 异步 POST JSON 请求（直接抛出异常）
    /// </summary>
    private static async Task<string> PostAsync(
        string url,
        object? postModel = null,
        string? authorizationToken = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("URL cannot be empty", nameof(url));

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        SetAuthorizationHeader(request, authorizationToken);
        request.Content = CreateJsonContent(postModel);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>
    /// 异步 PUT 请求（直接抛出异常）
    /// </summary>
    private static async Task<string> PutAsync(
        string url,
        object? putModel = null,
        string? authorizationToken = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("URL cannot be empty", nameof(url));

        using var request = new HttpRequestMessage(HttpMethod.Put, url);
        SetAuthorizationHeader(request, authorizationToken);
        request.Content = CreateJsonContent(putModel);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    #endregion

    #region 带重试的包装方法（指数退避 + 抖动）

    /// <summary>
    /// GET 请求（带重试）
    /// </summary>
    public static async Task<string> GetWithRetryAsync(
        string url,
        string? authorizationToken = null,
        int maxRetryAttempts = 3,
        int baseDelayMs = 1000,
        CancellationToken cancellationToken = default)
    {
        return await RetryPolicy.ExecuteAsync(
            async (ct) => await GetAsync(url, authorizationToken, ct),
            maxRetryAttempts,
            baseDelayMs,
            cancellationToken);
    }

    /// <summary>
    /// POST 请求（带重试）
    /// </summary>
    public static async Task<string> PostWithRetryAsync(
        string url,
        object? postModel = null,
        string? authorizationToken = null,
        int maxRetryAttempts = 3,
        int baseDelayMs = 1000,
        CancellationToken cancellationToken = default)
    {
        return await RetryPolicy.ExecuteAsync(
            async (ct) => await PostAsync(url, postModel, authorizationToken, ct),
            maxRetryAttempts,
            baseDelayMs,
            cancellationToken);
    }

    /// <summary>
    /// PUT 请求（带重试）
    /// </summary>
    public static async Task<string> PutWithRetryAsync(
        string url,
        object? putModel = null,
        string? authorizationToken = null,
        int maxRetryAttempts = 3,
        int baseDelayMs = 1000,
        CancellationToken cancellationToken = default)
    {
        return await RetryPolicy.ExecuteAsync(
            async (ct) => await PutAsync(url, putModel, authorizationToken, ct),
            maxRetryAttempts,
            baseDelayMs,
            cancellationToken);
    }

    #endregion

    #region 工具方法（私有）

    /// <summary>
    /// 设置 Authorization 头（每个请求独立，线程安全）
    /// </summary>
    private static void SetAuthorizationHeader(HttpRequestMessage request, string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("bearer", token);
        }
    }

    /// <summary>
    /// 创建 JSON 内容
    /// </summary>
    private static HttpContent? CreateJsonContent(object? model)
    {
        if (model == null)
            return null;
        var json = JsonConvert.SerializeObject(model);
        return new StringContent(json, Encoding.UTF8, "application/json");
    }

    private static class RetryPolicy
    {
        public static async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> action,
            int maxRetryAttempts,
            int baseDelayMs,
            CancellationToken cancellationToken)
        {
            int attempt = 0;
            while (true)
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return await action(cancellationToken);
                }
                catch (Exception ex) when (IsTransient(ex, cancellationToken) && attempt < maxRetryAttempts)
                {
                    attempt++;
                    double waitTime = baseDelayMs * Math.Pow(2, attempt - 1);
                    waitTime *= (0.8 + 0.4 * Random.Shared.NextDouble());

                    LogHelper.Warn($"[Retry] {attempt}/{maxRetryAttempts} after {(int)waitTime}ms | {ex.Message}");
                    await Task.Delay((int)waitTime, cancellationToken);
                }
                catch (Exception ex)
                {
                    LogHelper.Error($"[Failed] Non-transient or retries exhausted | {ex.Message}");
                    throw;
                }
            }
        }

        private static bool IsTransient(Exception ex, CancellationToken ct)
        {
            if (ct.IsCancellationRequested)
                return false;

            if (ex is OperationCanceledException)
                return true;

            if (ex is HttpRequestException httpEx)
            {
                var code = httpEx.StatusCode;
                if (!code.HasValue) return true;
                return (int)code >= 500 || (int)code == 408;
            }

            return false;
        }
    }

    #endregion
}
}
