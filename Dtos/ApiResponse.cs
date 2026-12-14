namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 统一 API 响应包装：
    /// <c>{ "success": true, "code": 0, "message": null, "data": { } }</c>。
    ///
    /// <para>
    /// 替代旧版 <c>OutputModel</c>（<c>Status/ErrType/Message/Rights/Data</c>）；
    /// 所有 <c>/api/*</c> 接口（含异常与模型校验失败）都返回本结构。
    /// </para>
    /// </summary>
    /// <typeparam name="T">返回数据类型。</typeparam>
    public sealed class ApiResponse<T>
    {
        /// <summary>业务是否成功。</summary>
        public bool Success { get; set; }

        /// <summary>业务码：0 = 成功；失败时为 HTTP 状态码或业务自定义码。</summary>
        public int Code { get; set; }

        /// <summary>提示信息（成功时通常为空）。</summary>
        public string? Message { get; set; }

        /// <summary>返回数据。</summary>
        public T? Data { get; set; }

        /// <summary>构造成功结果。</summary>
        public static ApiResponse<T> Ok(T data, string? message = null)
            => new() { Success = true, Code = 0, Message = message, Data = data };

        /// <summary>构造失败结果。</summary>
        public static ApiResponse<T> Fail(int code, string message, T? data = default)
            => new() { Success = false, Code = code, Message = message, Data = data };
    }

    /// <summary>统一响应工厂（无数据场景的语法糖）。</summary>
    public static class ApiResponse
    {
        /// <summary>构造成功结果（无数据）。</summary>
        public static ApiResponse<object?> Ok(string? message = null)
            => ApiResponse<object?>.Ok(null, message);

        /// <summary>构造失败结果（无数据）。</summary>
        public static ApiResponse<object?> Fail(int code, string message)
            => ApiResponse<object?>.Fail(code, message);
    }
}
