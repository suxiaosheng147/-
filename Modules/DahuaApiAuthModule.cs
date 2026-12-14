using DahuaMachineDocking.WebApi.Middleware;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.Auth;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// 接口鉴权模块：密钥库（client_id / client_secret / AccessToken）+ 请求校验中间件。
    ///
    /// <para>装配顺序：</para>
    /// <list type="number">
    /// <item><c>builder.AddDahuaApiAuth()</c> —— 注册配置、密钥库上下文与 <see cref="ApiClientService"/>；</item>
    /// <item><c>await app.EnsureDahuaApiAuthStorageAsync()</c> —— 启动时建表 + 补默认客户端；</item>
    /// <item><c>app.UseDahuaApiAuth()</c> —— 挂鉴权中间件（在 <c>MapControllers</c> 之前）。</item>
    /// </list>
    /// </summary>
    public static class DahuaApiAuthModule
    {
        /// <summary>注册鉴权所需的服务。</summary>
        public static IServiceCollection AddDahuaApiAuth(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddDahuaApiAuthStore(configuration);
            services.AddSingleton<ApiClientService>();

            return services;
        }

        /// <summary>装配鉴权中间件（<c>Enabled=false</c> 时整个中间件不挂载）。</summary>
        public static WebApplication UseDahuaApiAuth(this WebApplication app)
        {
            var options = app.Services.GetRequiredService<ApiAuthOptions>();

            if (!options.Enabled)
            {
                LogHelper.Info("接口鉴权已关闭（Dahua:ApiAuth:Enabled=false）：所有 /api 接口可匿名访问");
                return app;
            }

            // 显式 UseRouting：保证鉴权中间件能读到端点元数据（[AllowAnonymous]）
            app.UseRouting();
            app.UseMiddleware<ApiTokenAuthMiddleware>();

            var prefixes = options.ResolveProtectedPrefixes();
            LogHelper.Info($"接口鉴权已启用：保护路径 {string.Join(", ", prefixes)}；" +
                           $"换取 token：POST /api/auth/token");

            return app;
        }

        /// <summary>
        /// 启动时准备密钥表：建库建表 + 表里没有调用方时补一条默认客户端。
        /// 默认客户端的密钥来自配置；留空则随机生成并<b>在启动日志里打印一次</b>。
        /// </summary>
        public static async Task<WebApplication> EnsureDahuaApiAuthStorageAsync(this WebApplication app)
        {
            var options = app.Services.GetRequiredService<ApiAuthOptions>();

            if (!options.Enabled)
            {
                return app;
            }

            var clients = app.Services.GetRequiredService<ApiClientService>();

            var ready = await clients.EnsureCreatedAsync();
            if (!ready)
            {
                LogHelper.Error($"鉴权库未就绪：{clients.SchemaError ?? "未知原因"}（/api 请求将因无法校验 token 而被拒绝）");
                return app;
            }

            var generatedSecret = await clients.SeedDefaultClientAsync();

            if (!string.IsNullOrEmpty(generatedSecret))
            {
                var clientId = string.IsNullOrWhiteSpace(options.SeedClientId) ? "dahua-acs" : options.SeedClientId.Trim();

                LogHelper.Info(
                    "接口鉴权：已生成默认客户端密钥（只打印这一次，请立即保存）\n" +
                    $"  client_id     = {clientId}\n" +
                    $"  client_secret = {generatedSecret}\n" +
                    $"  换取 token    = POST /api/auth/token {{\"clientId\":\"{clientId}\",\"clientSecret\":\"<上面的密钥>\"}}");
            }

            return app;
        }
    }
}
