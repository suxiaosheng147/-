using log4net;

namespace DahuaMachineDocking.WebApi.Middleware
{
    /// <summary>
    /// 请求链路标识：
    ///
    /// <list type="number">
    /// <item>取客户端传入的 <c>X-Trace-Id</c>（便于网关/上游透传），没有则用 <c>HttpContext.TraceIdentifier</c>；</item>
    /// <item>写入响应头 <c>X-Trace-Id</c>，调用方可直接拿它来查日志；</item>
    /// <item>写入 log4net 的 <c>traceId</c> 属性（<c>LogicalThreadContext</c>，基于 AsyncLocal，可跨 await 传递），
    /// 日志 pattern 里的 <c>%property{traceId}</c> 即取自这里。</item>
    /// </list>
    ///
    /// <para>
    /// 必须挂在异常中间件<b>之前</b>，否则异常日志没有 traceId。
    /// </para>
    /// </summary>
    public sealed class RequestTraceMiddleware
    {
        /// <summary>链路标识请求/响应头名。</summary>
        public const string TraceHeaderName = "X-Trace-Id";

        /// <summary>log4net 属性名（与 log4net.config 的 %property{traceId} 对应）。</summary>
        public const string PropertyName = "traceId";

        private readonly RequestDelegate _next;

        public RequestTraceMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var traceId = context.Request.Headers[TraceHeaderName].FirstOrDefault();

            if (string.IsNullOrWhiteSpace(traceId))
            {
                traceId = context.TraceIdentifier;
            }

            traceId = traceId.Trim();

            context.TraceIdentifier = traceId;
            context.Response.Headers[TraceHeaderName] = traceId;
            LogicalThreadContext.Properties[PropertyName] = traceId;

            try
            {
                await _next(context);
            }
            finally
            {
                LogicalThreadContext.Properties.Remove(PropertyName);
            }
        }
    }
}
