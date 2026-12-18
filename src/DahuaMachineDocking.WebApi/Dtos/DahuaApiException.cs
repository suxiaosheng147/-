namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 业务异常：携带 HTTP 状态码与业务码，由
    /// <see cref="DahuaMachineDocking.WebApi.Middleware.ApiExceptionMiddleware"/> 统一转成
    /// <see cref="ApiResponse{T}"/>。
    ///
    /// <para>
    /// 用法：参数/前置条件不满足抛 400，设备侧失败抛 502，事件库未就绪抛 503。
    /// 未捕获的其它异常一律按 500 处理（不向外泄露堆栈）。
    /// </para>
    /// </summary>
    public class DahuaApiException : Exception
    {
        /// <summary>
        /// 构造业务异常。
        /// </summary>
        /// <param name="message">对外提示信息。</param>
        /// <param name="statusCode">HTTP 状态码，默认 400。</param>
        /// <param name="code">业务码，默认 -1（未指定）。</param>
        public DahuaApiException(
            string message,
            int statusCode = StatusCodes.Status400BadRequest,
            int? code = null)
            : base(message)
        {
            StatusCode = statusCode;
            Code = code ?? statusCode;
        }

        /// <summary>HTTP 状态码。</summary>
        public int StatusCode { get; }

        /// <summary>业务码。</summary>
        public int Code { get; }
    }
}
