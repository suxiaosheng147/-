//using Newtonsoft.Json;
//using System;
//using System.Collections.Generic;
//using System.Net;
//using System.Net.Http;
//using System.Text;
//using System.Threading.Tasks;

//public class HttpHelper
//{
//    // 静态 HttpClient 实例，以便在整个应用程序生命周期内复用
//    private static readonly HttpClient client = new();

//    static HttpHelper()
//    {
//        // 可以在此设置默认的一些请求配置，比如超时时间、基础地址等
//        // client.Timeout = TimeSpan.FromSeconds(30);
//    }

//    /// <summary>
//    /// 异步Post请求指定地址
//    /// </summary>
//    /// <param name="url">请求的URL</param>
//    /// <param name="postModel">可选的POST请求体</param>
//    /// <returns>异步返回响应内容</returns>

//    public static async Task<string> PostUrlAsync(string url, object? postModel = null, string authorizationToken = "")
//    {
//        try
//        {
//            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

//            using var client = new HttpClient();

//            // 如果提供了授权令牌，添加 Authorization 请求头
//            if (!string.IsNullOrWhiteSpace(authorizationToken))
//            {
//                var customHeaders = new Dictionary<string, string> { { "Authorization", "bearer " + authorizationToken } };

//                foreach (var header in customHeaders)
//                {
//                    client.DefaultRequestHeaders.Add(header.Key, header.Value);
//                }
//                //client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("bearer ", authorizationToken);
//            }


//            // 根据 postModel 是否为空来决定请求的 Content-Type
//            HttpContent content;

//            if (postModel != null)
//            {
//                // 如果有 postModel，使用 JSON 格式
//                content = new StringContent(JsonConvert.SerializeObject(postModel), Encoding.UTF8, "application/json");
//            }
//            else
//            {
//                // 使用x-www-form-urlencoded格式进行POST请求
//                content = new StringContent(string.Empty, Encoding.UTF8, "application/x-www-form-urlencoded");

//            }

//            // 发起POST请求并等待响应
//            HttpResponseMessage response = await client.PostAsync(url, content);

//            // 确保响应成功
//            response.EnsureSuccessStatusCode();

//            // 获取响应内容
//            string result = await response.Content.ReadAsStringAsync();

//            return result;
//        }
//        catch (Exception ex)
//        {
//            // 在捕获异常时记录错误日志
//            Console.WriteLine($"Error occurred: {ex.Message}");
//            // 可以根据需要选择抛出异常或返回特定的错误信息
//            return "";
//        }
//    }


//    /// <summary>
//    /// 异步Get请求指定地址
//    /// </summary>
//    /// <param name="url">请求的URL</param>
//    /// <param name="authorizationToken">授权令牌</param>
//    /// <returns>异步返回响应内容</returns>
//    public static async Task<string> GetUrlAsync(string url, string authorizationToken = "")
//    {
//        try
//        {
//            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13 | SecurityProtocolType.Tls11;
//            using var client = new HttpClient();

//            // 如果提供了授权令牌，添加 Authorization 请求头
//            if (!string.IsNullOrWhiteSpace(authorizationToken))
//            {
//                var customHeaders = new Dictionary<string, string> { { "Authorization", "bearer " + authorizationToken } };

//                foreach (var header in customHeaders)
//                {
//                    client.DefaultRequestHeaders.Add(header.Key, header.Value);
//                }
//                //client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("bearer ", authorizationToken);
//            }
//            // 发起POST请求并等待响应
//            HttpResponseMessage response = await client.GetAsync(url);

//            // 确保响应成功
//            response.EnsureSuccessStatusCode();

//            // 获取响应内容
//            string result = await response.Content.ReadAsStringAsync();

//            return result;
//        }
//        catch (Exception ex)
//        {
//            // 在捕获异常时记录错误日志
//            Console.WriteLine($" Data:{DateTime.Now}  Error occurred: {ex.Message} " + url);
//            // 可以根据需要选择抛出异常或返回特定的错误信息
//            return "";
//        }
//    }

//    /// <summary>
//    /// 异步Get请求指定地址（带重试机制）
//    /// </summary>
//    /// <param name = "url" > 请求的URL </ param >
//    /// < param name="authorizationToken">授权令牌</param>
//    /// <param name = "maxRetryAttempts" > 最大重试次数（默认3次）</param>
//    /// <param name = "delayBetweenRetries" > 重试之间的基础延迟时间（毫秒，默认500ms）</param>
//    /// <returns>异步返回响应内容</returns>
//    //public static async Task<string> GetUrlAsync(
//    //    string url,
//    //    string authorizationToken = "",
//    //    int maxRetryAttempts = 3,
//    //    int delayBetweenRetries = 500)
//    //{
//    //    int retryCount = 0;

//    //    while (true)
//    //    {
//    //        try
//    //        {
//    //            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13 | SecurityProtocolType.Tls11;
//    //            using var client = new HttpClient();

//    //            如果提供了授权令牌，添加 Authorization 请求头
//    //            if (!string.IsNullOrWhiteSpace(authorizationToken))
//    //            {
//    //                var customHeaders = new Dictionary<string, string> { { "Authorization", "bearer " + authorizationToken } };

//    //                foreach (var header in customHeaders)
//    //                {
//    //                    client.DefaultRequestHeaders.Add(header.Key, header.Value);
//    //                }
//    //            }

//    //            发起GET请求并等待响应
//    //           HttpResponseMessage response = await client.GetAsync(url);

//    //            确保响应成功
//    //            response.EnsureSuccessStatusCode();

//    //            获取响应内容
//    //            string result = await response.Content.ReadAsStringAsync();

//    //            return result;
//    //        }
//    //        catch (Exception ex) when (retryCount < maxRetryAttempts)
//    //        {
//    //            retryCount++;

//    //            计算退避延迟（指数退避策略）
//    //            double delay = delayBetweenRetries * Math.Pow(2, retryCount - 1);

//    //            添加随机抖动以避免多个客户端同时重试
//    //           Random jitterer = new Random();
//    //            delay = delay * (0.8 + 0.4 * jitterer.NextDouble());

//    //            记录重试信息
//    //            Console.WriteLine($"{DateTime.Now} 请求失败，正在进行第 {retryCount} 次重试，等待 {delay:F0}ms 后重试。错误: {ex.Message}; URL：{url}");

//    //            等待一段时间后重试
//    //           await Task.Delay(TimeSpan.FromMilliseconds(delay));
//    //        }
//    //        catch (Exception ex)
//    //        {
//    //            在捕获异常且达到最大重试次数时记录错误日志
//    //            Console.WriteLine($"{DateTime.Now}请求失败，已达到最大重试次数 {maxRetryAttempts}。最终错误: {ex.Message} " + url);

//    //            可以根据需要选择抛出异常或返回特定的错误信息
//    //            return "";
//    //        }
//    //    }
//    //}

//    /// <summary>
//    /// 异步Put请求指定地址（带重试机制）
//    /// </summary>
//    /// <param name="url">请求的URL</param>
//    /// <param name="postModel">可选的POST请求体</param>
//    /// <param name="authorizationToken">授权令牌</param>
//    /// <param name="maxRetryAttempts">最大重试次数（默认3次）</param>
//    /// <param name="delayBetweenRetries">重试之间的基础延迟时间（毫秒，默认500ms）</param>
//    /// <returns>异步返回响应内容</returns>
//    public static async Task<string> PutUrlAsync(
//        string url,
//        object? postModel = null,
//        string authorizationToken = "",
//        int maxRetryAttempts = 3,
//        int delayBetweenRetries = 500)
//    {
//        int retryCount = 0;
//        string json= JsonHepler.ToJson(postModel);
//        while (true)
//        {
//            try
//            {
//                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13 | SecurityProtocolType.Tls11;
//                using var client = new HttpClient();

//                // 设置超时时间，避免长时间等待
//                client.Timeout = TimeSpan.FromSeconds(30);

//                // 如果提供了授权令牌，添加 Authorization 请求头
//                if (!string.IsNullOrWhiteSpace(authorizationToken))
//                {
//                    var customHeaders = new Dictionary<string, string> { { "Authorization", "bearer " + authorizationToken } };

//                    foreach (var header in customHeaders)
//                    {
//                        client.DefaultRequestHeaders.Add(header.Key, header.Value);
//                    }
//                }

//                // 根据 postModel 是否为空来决定请求的 Content-Type
//                HttpContent content;

//                if (postModel != null)
//                {
//                    // 如果有 postModel，使用 JSON 格式
//                    content = new StringContent(json, Encoding.UTF8, "application/json");
//                }
//                else
//                {
//                    // 使用x-www-form-urlencoded格式进行POST请求
//                    content = new StringContent(string.Empty, Encoding.UTF8, "application/x-www-form-urlencoded");
//                }

//                // 发起PUT请求并等待响应
//                HttpResponseMessage response = await client.PutAsync(url, content);

//                // 确保响应成功
//                response.EnsureSuccessStatusCode();

//                // 获取响应内容
//                string result = await response.Content.ReadAsStringAsync();
//                return result;
//            }
//            catch (Exception ex) when (retryCount < maxRetryAttempts)
//            {
//                retryCount++;

//                // 计算退避延迟（指数退避策略）
//                double delay = delayBetweenRetries * Math.Pow(2, retryCount - 1);

//                // 添加随机抖动以避免多个客户端同时重试
//                Random jitterer = new Random();
//                delay = delay * (0.8 + 0.4 * jitterer.NextDouble());

//                // 记录重试信息
//                Console.WriteLine($"{DateTime.Now} PutUrlAsync 请求失败，正在进行第 {retryCount} 次重试，等待 {delay:F0}ms 后重试。错误: {ex.Message}; URL：{url} Josn：{json}");

//                // 等待一段时间后重试
//                await Task.Delay(TimeSpan.FromMilliseconds(delay));
//            }
//            catch (Exception ex)
//            {
//                // 在捕获异常且达到最大重试次数时记录错误日志
//                Console.WriteLine($"{DateTime.Now} PutUrlAsync 请求失败，已达到最大重试次数 {maxRetryAttempts}。最终错误: {ex.Message} , Josn：{json}" + url );

//                // 可以根据需要选择抛出异常或返回特定的错误信息
//                return "";
//            }
//        }



//    }
//    /// <summary>
//    /// 异步Put请求指定地址（带重试机制）
//    /// </summary>
//    /// <param name="url">请求的URL</param>
//    /// <param name="postModel">可选的POST请求体</param>
//    /// <param name="authorizationToken">授权令牌</param>
//    /// <param name="maxRetryAttempts">最大重试次数（默认3次）</param>
//    /// <param name="delayBetweenRetries">重试之间的基础延迟时间（毫秒，默认500ms）</param>
//    /// <returns>异步返回响应内容</returns>
//    public static async Task<string> PutUrl1Async(
//        string url,
//        string? postModel = null,
//        string authorizationToken = "",
//        int maxRetryAttempts = 3,
//        int delayBetweenRetries = 500)
//    {
//        int retryCount = 0;

//        while (true)
//        {
//            try
//            {
//                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13 | SecurityProtocolType.Tls11;
//                using var client = new HttpClient();

//                // 设置超时时间，避免长时间等待
//                client.Timeout = TimeSpan.FromSeconds(30);

//                // 如果提供了授权令牌，添加 Authorization 请求头
//                if (!string.IsNullOrWhiteSpace(authorizationToken))
//                {
//                    var customHeaders = new Dictionary<string, string> { { "Authorization", "bearer " + authorizationToken } };

//                    foreach (var header in customHeaders)
//                    {
//                        client.DefaultRequestHeaders.Add(header.Key, header.Value);
//                    }
//                }

//                // 根据 postModel 是否为空来决定请求的 Content-Type
//                HttpContent content;

//                if (postModel != null)
//                {
//                    // 如果有 postModel，使用 JSON 格式
//                    content = new StringContent(postModel, Encoding.UTF8, "application/json");
//                }
//                else
//                {
//                    // 使用x-www-form-urlencoded格式进行POST请求
//                    content = new StringContent(string.Empty, Encoding.UTF8, "application/x-www-form-urlencoded");
//                }

//                // 发起PUT请求并等待响应
//                HttpResponseMessage response = await client.PutAsync(url, content);

//                // 确保响应成功
//                response.EnsureSuccessStatusCode();

//                // 获取响应内容
//                string result = await response.Content.ReadAsStringAsync();
//                return result;
//            }
//            catch (Exception ex) when (retryCount < maxRetryAttempts)
//            {
//                retryCount++;

//                // 计算退避延迟（指数退避策略）
//                double delay = delayBetweenRetries * Math.Pow(2, retryCount - 1);

//                // 添加随机抖动以避免多个客户端同时重试
//                Random jitterer = new Random();
//                delay = delay * (0.8 + 0.4 * jitterer.NextDouble());

//                // 记录重试信息
//                Console.WriteLine($"{DateTime.Now} PutUrlAsync 请求失败，正在进行第 {retryCount} 次重试，等待 {delay:F0}ms 后重试。错误: {ex.Message}; URL：{url} Josn：{postModel}");

//                // 等待一段时间后重试
//                await Task.Delay(TimeSpan.FromMilliseconds(delay));
//            }
//            catch (Exception ex)
//            {
//                // 在捕获异常且达到最大重试次数时记录错误日志
//                Console.WriteLine($"{DateTime.Now} PutUrlAsync 请求失败，已达到最大重试次数 {maxRetryAttempts}。最终错误: {ex.Message} , Josn：{postModel}" + url);

//                // 可以根据需要选择抛出异常或返回特定的错误信息
//                return "";
//            }
//        }



//    }

//}




//using Newtonsoft.Json;
//using System.Net;
//using System.Text;

///// <summary>
///// .NET Core 控制台专用 HTTP 请求工具类（带取消、重试、单例HttpClient）
///// </summary>
//public static class HttpHelper
//{
//    /// <summary>
//    /// 全局单例 HttpClient（官方强制推荐，避免套接字泄漏）
//    /// </summary>
//    private static readonly HttpClient _httpClient;

//    static HttpHelper()
//    {
//        // 初始化 HttpClient
//        _httpClient = new HttpClient();

//        // 统一 TLS 配置（一次设置即可）
//        ServicePointManager.SecurityProtocol =
//            SecurityProtocolType.Tls11 |
//            SecurityProtocolType.Tls12 |
//            SecurityProtocolType.Tls13;

//        // 默认超时 30s
//        _httpClient.Timeout = TimeSpan.FromSeconds(30);
//    }

//    #region Get 请求（带取消 / 带重试）

//    /// <summary>
//    /// 异步 Get 请求
//    /// </summary>
//    public static async Task<string> GetUrlAsync(
//        string url,
//        string authorizationToken = "",
//        CancellationToken cancellationToken = default)
//    {
//        if (string.IsNullOrWhiteSpace(url))
//            return string.Empty;

//        try
//        {
//            AddAuthorizationHeader(authorizationToken);

//            // 发起请求 + 支持取消
//            using var response = await _httpClient.GetAsync(url, cancellationToken);
//            response.EnsureSuccessStatusCode();
//            return await response.Content.ReadAsStringAsync(cancellationToken);
//        }
//        catch (Exception ex)
//        {
//            Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [GetError] {ex.Message} | Url:{url}");
//            return string.Empty;
//        }
//    }

//    /// <summary>
//    /// 异步 Get 请求（带指数退避重试机制 + 取消）
//    /// </summary>
//    public static async Task<string> GetUrlWithRetryAsync(
//        string url,
//        string authorizationToken = "",
//        int maxRetryAttempts = 3,
//        int delayMs = 500,
//        CancellationToken cancellationToken = default)
//    {
//        int retry = 0;
//        var random = new Random();

//        while (true)
//        {
//            try
//            {
//                cancellationToken.ThrowIfCancellationRequested();
//                return await GetUrlAsync(url, authorizationToken, cancellationToken);
//            }
//            catch (Exception ex) when (retry < maxRetryAttempts)
//            {
//                retry++;
//                // 指数退避 + 抖动
//                double waitTime = delayMs * Math.Pow(2, retry - 1);
//                waitTime *= 0.8 + 0.4 * random.NextDouble();

//                Console.WriteLine($"{DateTime.Now:HH:mm:ss} [GetRetry] 第{retry}次重试，等待{(int)waitTime}ms | {ex.Message}");

//                // 等待期间支持取消
//                await Task.Delay((int)waitTime, cancellationToken);
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [GetFailed] 重试耗尽 | {ex.Message} | {url}");
//                return string.Empty;
//            }
//        }
//    }

//    #endregion

//    #region Post 请求（带取消）

//    /// <summary>
//    /// 异步 Post JSON 请求
//    /// </summary>
//    public static async Task<string> PostUrlAsync(
//        string url,
//        object? postModel = null,
//        string authorizationToken = "",
//        CancellationToken cancellationToken = default)
//    {
//        if (string.IsNullOrWhiteSpace(url))
//            return string.Empty;

//        try
//        {
//            AddAuthorizationHeader(authorizationToken);
//            using var content = CreateJsonContent(postModel);

//            using var response = await _httpClient.PostAsync(url, content, cancellationToken);
//            response.EnsureSuccessStatusCode();
//            return await response.Content.ReadAsStringAsync(cancellationToken);
//        }
//        catch (Exception ex)
//        {
//            Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [PostError] {ex.Message} | Url:{url}");
//            return string.Empty;
//        }
//    }

//    #endregion

//    #region Put 请求（对象/字符串 + 取消 + 重试）

//    /// <summary>
//    /// 异步 Put 请求（传入对象）
//    /// </summary>
//    public static async Task<string> PutUrlAsync(
//        string url,
//        object? postModel = null,
//        string authorizationToken = "",
//        int maxRetryAttempts = 3,
//        int delayMs = 500,
//        CancellationToken cancellationToken = default)
//    {
//        var json = JsonConvert.SerializeObject(postModel);
//        return await PutUrlWithJsonAsync(url, json, authorizationToken, maxRetryAttempts, delayMs, cancellationToken);
//    }

//    /// <summary>
//    /// 异步 Put 请求（直接传入 JSON 字符串）
//    /// </summary>
//    private static async Task<string> PutUrlWithJsonAsync(
//        string url,
//        string? json = null,
//        string authorizationToken = "",
//        int maxRetryAttempts = 3,
//        int delayMs = 500,
//        CancellationToken cancellationToken = default)
//    {
//        int retry = 0;
//        var random = new Random();

//        while (true)
//        {
//            try
//            {
//                cancellationToken.ThrowIfCancellationRequested();
//                if (string.IsNullOrWhiteSpace(url))
//                    return string.Empty;

//                AddAuthorizationHeader(authorizationToken);
//                using var content = CreateJsonContent(json);

//                using var response = await _httpClient.PutAsync(url, content, cancellationToken);
//                response.EnsureSuccessStatusCode();
//                return await response.Content.ReadAsStringAsync(cancellationToken);
//            }
//            catch (Exception ex) when (retry < maxRetryAttempts)
//            {
//                retry++;
//                double waitTime = delayMs * Math.Pow(2, retry - 1);
//                waitTime *= 0.8 + 0.4 * random.NextDouble();

//                Console.WriteLine($"{DateTime.Now:HH:mm:ss} [PutRetry] 第{retry}次重试 | {ex.Message}");
//                await Task.Delay((int)waitTime, cancellationToken);
//            }
//            catch (Exception ex)
//            {
//                Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [PutFailed] {ex.Message} | {url} | Json:{json}");
//                return string.Empty;
//            }
//        }
//    }

//    #endregion

//    #region 工具方法

//    /// <summary>
//    /// 添加 bearer Token 授权头
//    /// </summary>
//    private static void AddAuthorizationHeader(string token)
//    {
//        if (string.IsNullOrWhiteSpace(token))
//        {
//            _httpClient.DefaultRequestHeaders.Remove("Authorization");
//            return;
//        }

//        var header = $"bearer {token}";
//        if (_httpClient.DefaultRequestHeaders.Contains("Authorization"))
//            _httpClient.DefaultRequestHeaders.Remove("Authorization");

//        _httpClient.DefaultRequestHeaders.Add("Authorization", header);
//    }

//    /// <summary>
//    /// 创建 JSON 请求体
//    /// </summary>
//    private static StringContent CreateJsonContent(object? model)
//    {
//        if (model == null)
//            return new StringContent(string.Empty, Encoding.UTF8, "application/json");

//        var json = JsonConvert.SerializeObject(model);
//        return new StringContent(json, Encoding.UTF8, "application/json");
//    }

//    /// <summary>
//    /// 创建 JSON 请求体（直接传字符串）
//    /// </summary>
//    private static StringContent CreateJsonContent(string? json)
//    {
//        return new StringContent(json ?? string.Empty, Encoding.UTF8, "application/json");
//    }

//    #endregion
//}



using Newtonsoft.Json;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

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

                    Console.WriteLine($"[Retry] {attempt}/{maxRetryAttempts} after {(int)waitTime}ms | {ex.Message}");
                    await Task.Delay((int)waitTime, cancellationToken);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Failed] Non-transient or retries exhausted | {ex.Message}");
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