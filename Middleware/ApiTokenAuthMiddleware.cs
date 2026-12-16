using DahuaMachineDocking.WebApi.Data.Auth;
using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.Auth;
using Microsoft.AspNetCore.Authorization;

namespace DahuaMachineDocking.WebApi.Middleware
{
    /// <summary>
    /// 接口鉴权中间件：请求必须携带有效 AccessToken 才会继续。
    ///
    /// <para>token 依次从下列位置取，命中即用：</para>
    /// <list type="number">
    /// <item><c>Authorization: Bearer &lt;token&gt;</c>（标准写法）；</item>
    /// <item>请求头 <c>X-Access-Token</c>（名字可配，同时兼容 <c>AccessToken</c>）；</item>
    /// <item>查询参数 <c>?accessToken=</c> / <c>?access_token=</c>（<c>AllowQueryToken=true</c> 时）。</item>
    /// </list>
    ///
    /// <para>
    /// 只保护 <c>Dahua:ApiAuth:ProtectedPrefixes</c> 命中的路径（默认 <c>/api</c>）：
    /// Swagger、内置页面、<c>/health</c>、<c>/</c> 不受影响；
    /// 标了 <see cref="AllowAnonymousAttribute"/> 的动作（换取 token）也直接放行。
    /// </para>
    /// </summary>
    public sealed class ApiTokenAuthMiddleware
    {
        /// <summary>校验通过的调用方会放进 <c>HttpContext.Items</c> 的这个键下。</summary>
        public const string ClientItemKey = "ApiAuthClient";

        private static readonly string[] QueryTokenNames = { "accessToken", "access_token" };

        private readonly RequestDelegate _next;
        private readonly ApiAuthOptions _options;
        private readonly ILogger<ApiTokenAuthMiddleware> _logger;

        public ApiTokenAuthMiddleware(
            RequestDelegate next,
            ApiAuthOptions options,
            ILogger<ApiTokenAuthMiddleware> logger)
        {
            _next = next;
            _options = options;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context, ApiClientService clients)
        {
            if (!_options.Enabled || !RequiresAuth(context))
            {
                await _next(context);
                return;
            }

            var token = ResolveToken(context.Request);

            if (string.IsNullOrWhiteSpace(token))
            {
                await RejectAsync(context, "缺少 AccessToken：请先 POST /api/auth/token 用 client_id / client_secret 换取，再在请求头带上 Authorization: Bearer <accessToken>。");
                return;
            }

            var ip = context.Connection.RemoteIpAddress?.ToString();

            var client = await clients.AuthenticateAsync(
                token,
                ip,
                context.Request.Method,
                context.Request.Path.Value,
                context.RequestAborted);

            if (client is null)
            {
                _logger.LogWarning(
                    "接口鉴权失败：AccessToken 无效 / 已过期 / 客户端已停用，{Method} {Path}，来源 IP={Ip}",
                    context.Request.Method,
                    context.Request.Path,
                    ip);

                await RejectAsync(context, "AccessToken 无效、已过期或客户端已停用，请重新换取。");
                return;
            }

            context.Items[ClientItemKey] = client;

            await _next(context);
        }

        /// <summary>取当前请求校验通过的调用方（未鉴权 / 鉴权未启用时为 null）。</summary>
        public static ApiClient? GetClient(HttpContext context)
            => context.Items.TryGetValue(ClientItemKey, out var value) ? value as ApiClient : null;

        private bool RequiresAuth(HttpContext context)
        {
            // CORS 预检不带 Authorization，交给 CORS 中间件处理
            if (HttpMethods.IsOptions(context.Request.Method))
            {
                return false;
            }

            // [AllowAnonymous] 的动作直接放行（例如换取 token）
            if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                return false;
            }

            var path = context.Request.Path;

            foreach (var excluded in _options.ExcludePaths)
            {
                if (!string.IsNullOrWhiteSpace(excluded) && Matches(path, excluded.Trim()))
                {
                    return false;
                }
            }

            var prefixes = _options.ResolveProtectedPrefixes();
            if (prefixes.Count == 0)
            {
                return true;
            }

            foreach (var prefix in prefixes)
            {
                if (!string.IsNullOrWhiteSpace(prefix) &&
                    path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>路径匹配：完全相等或以 "前缀/" 开头（按路径段比较，避免 /api 命中 /apix）。</summary>
        private static bool Matches(PathString path, string pattern)
        {
            var normalized = pattern.Replace('\\', '/');
            var index = normalized.IndexOf('?', StringComparison.Ordinal);

            if (index >= 0)
            {
                normalized = normalized[..index];
            }

            if (normalized.Length == 0)
            {
                return false;
            }

            return path.Equals(new PathString(normalized))
                   || path.StartsWithSegments(new PathString(normalized), StringComparison.OrdinalIgnoreCase);
        }

        private string? ResolveToken(HttpRequest request)
        {
            // 1) Authorization: Bearer <token>
            var authorization = request.Headers.Authorization.ToString();
            if (!string.IsNullOrWhiteSpace(authorization))
            {
                var trimmed = authorization.Trim();
                if (trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed[7..].Trim();
                }
            }

            // 2) 自定义请求头（默认 X-Access-Token，同时兼容 AccessToken）
            var token = ReadHeader(request, _options.TokenHeaderName);
            if (!string.IsNullOrWhiteSpace(token))
            {
                return token;
            }

            token = ReadHeader(request, "AccessToken");
            if (!string.IsNullOrWhiteSpace(token))
            {
                return token;
            }

            // 3) 查询参数（可选）
            if (_options.AllowQueryToken)
            {
                foreach (var name in QueryTokenNames)
                {
                    var value = request.Query[name].ToString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        return value.Trim();
                    }
                }
            }

            return null;
        }

        private static string? ReadHeader(HttpRequest request, string? headerName)
        {
            if (string.IsNullOrWhiteSpace(headerName))
            {
                return null;
            }

            var value = request.Headers[headerName.Trim()].ToString();

            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static async Task RejectAsync(HttpContext context, string message)
        {
            if (context.Response.HasStarted)
            {
                return;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";

            await context.Response.WriteAsJsonAsync(
                ApiResponse<object?>.Fail(StatusCodes.Status401Unauthorized, message));
        }
    }
}
