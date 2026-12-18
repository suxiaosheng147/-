namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备交互结果分类。用于统一表达"为什么失败、能不能重试"，
    /// 替代 <c>bool</c> / <c>(bool, string)</c> 这类丢失原因的返回形态。
    /// </summary>
    public enum DeviceErrorCode
    {
        /// <summary>无错误。</summary>
        None = 0,

        /// <summary>设备离线 / 登录句柄失效 / 网络断开（可重试）。</summary>
        Offline,

        /// <summary>SDK 调用超时（可重试）。</summary>
        Timeout,

        /// <summary>设备忙 / 资源不足（可重试）。</summary>
        Busy,

        /// <summary>设备明确拒绝（权限不足、参数非法、记录已存在等，不重试）。</summary>
        DeviceRejected,

        /// <summary>设备上不存在该记录（不重试）。</summary>
        NotFound,

        /// <summary>设备 / 型号不支持该能力（不重试）。</summary>
        NotSupported,

        /// <summary>调用方入参不合法（不重试）。</summary>
        InvalidArgument,

        /// <summary>未分类（保守按不可重试处理）。</summary>
        Unknown,
    }

    /// <summary>设备交互错误（结构化）。</summary>
    public sealed class DeviceError
    {
        /// <summary>错误分类。</summary>
        public DeviceErrorCode Code { get; init; } = DeviceErrorCode.None;

        /// <summary>面向调用方的说明。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>SDK 原始错误串（<c>NETClient.GetLastError()</c>），便于排查。</summary>
        public string? RawError { get; init; }

        /// <summary>出错的操作名（如 <c>SetPersonCard.Add</c>）。</summary>
        public string? Operation { get; init; }

        /// <summary>是否可重试（设备离线 / 超时 / 忙）。</summary>
        public bool Retryable => Code is DeviceErrorCode.Offline or DeviceErrorCode.Timeout or DeviceErrorCode.Busy;

        /// <summary>无错误实例。</summary>
        public static DeviceError None { get; } = new();

        /// <summary>按分类构造。</summary>
        public static DeviceError Create(DeviceErrorCode code, string message, string? operation = null, string? rawError = null)
            => new()
            {
                Code = code,
                Message = message,
                Operation = operation,
                RawError = rawError,
            };
    }

    /// <summary>设备交互结果（无数据）。</summary>
    public sealed class DeviceResult
    {
        /// <summary>是否成功。</summary>
        public bool Success { get; init; }

        /// <summary>错误信息（成功时为 <see cref="DeviceError.None"/>）。</summary>
        public DeviceError Error { get; init; } = DeviceError.None;

        /// <summary>错误分类（成功为 <see cref="DeviceErrorCode.None"/>）。</summary>
        public DeviceErrorCode Code => Error.Code;

        /// <summary>是否可重试。</summary>
        public bool Retryable => Error.Retryable;

        /// <summary>提示信息（成功时为自定义文案，失败时为错误说明）。</summary>
        public string? Message { get; init; }

        /// <summary>构造成功结果。</summary>
        public static DeviceResult Ok(string? message = null)
            => new() { Success = true, Message = message };

        /// <summary>构造失败结果。</summary>
        public static DeviceResult Fail(DeviceErrorCode code, string message, string? operation = null, string? rawError = null)
            => new()
            {
                Success = false,
                Message = message,
                Error = DeviceError.Create(code, message, operation, rawError),
            };

        /// <summary>
        /// 从旧的 <c>(bool, string)</c> 形态转换：失败时按错误文本自动分类。
        /// </summary>
        public static DeviceResult FromLegacy(bool success, string? message, string? operation = null)
        {
            if (success)
            {
                return Ok(message);
            }

            var text = string.IsNullOrWhiteSpace(message) ? "设备操作失败（原因未知）" : message.Trim();
            var code = SdkErrorCatalog.Classify(text);

            return Fail(code, text, operation);
        }
    }

    /// <summary>设备交互结果（带数据）。</summary>
    public sealed class DeviceResult<T>
    {
        /// <summary>是否成功。</summary>
        public bool Success { get; init; }

        /// <summary>错误信息（成功时为 <see cref="DeviceError.None"/>）。</summary>
        public DeviceError Error { get; init; } = DeviceError.None;

        /// <summary>错误分类。</summary>
        public DeviceErrorCode Code => Error.Code;

        /// <summary>是否可重试。</summary>
        public bool Retryable => Error.Retryable;

        /// <summary>提示信息。</summary>
        public string? Message { get; init; }

        /// <summary>返回数据（失败时为 default）。</summary>
        public T? Data { get; init; }

        /// <summary>构造成功结果。</summary>
        public static DeviceResult<T> Ok(T data, string? message = null)
            => new() { Success = true, Data = data, Message = message };

        /// <summary>构造失败结果。</summary>
        public static DeviceResult<T> Fail(DeviceErrorCode code, string message, string? operation = null, string? rawError = null)
            => new()
            {
                Success = false,
                Message = message,
                Error = DeviceError.Create(code, message, operation, rawError),
            };
    }

    /// <summary>批量操作结果（部分失败可追溯）。</summary>
    public sealed class DeviceBatchResult
    {
        /// <summary>成功条数。</summary>
        public int Succeeded { get; set; }

        /// <summary>失败条数。</summary>
        public int Failed { get; set; }

        /// <summary>逐条错误（仅失败项）。</summary>
        public List<DeviceError> Errors { get; } = new();

        /// <summary>是否全部成功。</summary>
        public bool Success => Failed == 0;

        /// <summary>总条数。</summary>
        public int Total => Succeeded + Failed;

        /// <summary>记录一条失败。</summary>
        public void AddFailure(DeviceErrorCode code, string message, string? operation = null, string? rawError = null)
        {
            Failed++;
            Errors.Add(DeviceError.Create(code, message, operation, rawError));
        }

        /// <summary>记录一条成功。</summary>
        public void AddSuccess() => Succeeded++;
    }
}
