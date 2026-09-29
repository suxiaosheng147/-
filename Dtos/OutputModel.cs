namespace DahuaMachineDocking.WebApi.Dtos
{
    /// <summary>
    /// 统一输出模型
    /// </summary>
    /// <typeparam name="T">返回数据类型</typeparam>
    public class OutputModel<T>
    {
        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Status { get; set; }

        /// <summary>
        /// 是否显示提示（1：显示，其余：不显示）
        /// </summary>
        public int ErrType { get; set; }

        /// <summary>
        /// 提示信息
        /// </summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// 拥有的权限数组
        /// </summary>
        public List<string>? Rights { get; set; }

        /// <summary>
        /// 返回数据
        /// </summary>
        public T? Data { get; set; }
    }

    /// <summary>
    /// 统一输出模型（权限以对象返回）
    /// </summary>
    /// <typeparam name="T">权限对象类型</typeparam>
    public class OutputModel1<T>
    {
        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool Status { get; set; }

        /// <summary>
        /// 是否显示提示（1：显示，其余：不显示）
        /// </summary>
        public int ErrType { get; set; }

        /// <summary>
        /// 提示信息
        /// </summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// 拥有的权限对象
        /// </summary>
        public T? Rights { get; set; }
    }

    /// <summary>
    /// 统一输出模型工厂
    /// </summary>
    public static class OutputModel
    {
        /// <summary>提示级别：需要前端弹出提示</summary>
        public const int ErrTypeShow = 1;

        /// <summary>提示级别：静默，不弹提示</summary>
        public const int ErrTypeSilent = 0;

        /// <summary>
        /// 构造成功结果（带数据）
        /// </summary>
        /// <typeparam name="T">数据类型</typeparam>
        /// <param name="data">返回数据</param>
        /// <param name="message">提示信息</param>
        /// <param name="rights">权限数组</param>
        public static OutputModel<T> Ok<T>(T? data, string message = "操作成功", List<string>? rights = null)
            => new()
            {
                Status = true,
                ErrType = ErrTypeSilent,
                Message = message,
                Rights = rights,
                Data = data
            };

        /// <summary>
        /// 构造成功结果（无数据）
        /// </summary>
        /// <param name="message">提示信息</param>
        public static OutputModel<object?> Ok(string message = "操作成功")
            => new()
            {
                Status = true,
                ErrType = ErrTypeSilent,
                Message = message,
                Data = null
            };

        /// <summary>
        /// 构造失败结果（带数据）
        /// </summary>
        /// <typeparam name="T">数据类型</typeparam>
        /// <param name="message">提示信息</param>
        /// <param name="errType">是否显示提示（1：显示）</param>
        /// <param name="data">附加数据，例如设备回传的明细</param>
        public static OutputModel<T> Fail<T>(string message, int errType = ErrTypeShow, T? data = default)
            => new()
            {
                Status = false,
                ErrType = errType,
                Message = message,
                Data = data
            };

        /// <summary>
        /// 构造失败结果（无数据）
        /// </summary>
        /// <param name="message">提示信息</param>
        /// <param name="errType">是否显示提示（1：显示）</param>
        public static OutputModel<object?> Fail(string message, int errType = ErrTypeShow)
            => new()
            {
                Status = false,
                ErrType = errType,
                Message = message,
                Data = null
            };
    }
}
