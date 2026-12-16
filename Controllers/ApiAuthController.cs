using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Middleware;
using DahuaMachineDocking.WebApi.Models.Auth;
using DahuaMachineDocking.WebApi.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DahuaMachineDocking.WebApi.Controllers
{
    /// <summary>
    /// 接口鉴权：用 client_id / client_secret 换 AccessToken，并管理调用方与访问日志。
    ///
    /// <para>
    /// 除 <c>POST /api/auth/token</c> 外，<b>所有 /api 请求都必须带有效 AccessToken</b>，否则 401。
    /// 管理接口只要求"持有有效 token"，没有角色区分——建议只给运维保留一个 client，
    /// 并在网关层把 <c>/api/auth/clients*</c> 限制到内网来源。
    /// </para>
    /// </summary>
    [ApiController]
    [Route("api/auth")]
    [Tags("接口鉴权")]
    [Produces("application/json")]
    public sealed class ApiAuthController : ControllerBase
    {
        private readonly ApiClientService _clients;
        private readonly ILogger<ApiAuthController> _logger;

        public ApiAuthController(ApiClientService clients, ILogger<ApiAuthController> logger)
        {
            _clients = clients;
            _logger = logger;
        }

        /// <summary>用 client_id + client_secret 换取 AccessToken（唯一免鉴权的接口）。</summary>
        [AllowAnonymous]
        [HttpPost("token")]
        public async Task<ApiResponse<ApiTokenDto>> ExchangeToken(
            [FromBody] ExchangeTokenRequest request,
            CancellationToken cancellationToken)
        {
            var token = await _clients.ExchangeTokenAsync(request, cancellationToken);

            LogHelper.Info($"已为客户端 {token.ClientId} 签发 AccessToken（过期时间：{token.ExpiresAt?.ToString() ?? "永不过期"}）");

            return ApiResponse<ApiTokenDto>.Ok(token);
        }

        /// <summary>校验当前 token，返回调用方信息。</summary>
        [HttpGet("token/verify")]
        public ActionResult<ApiResponse<object>> Verify()
        {
            var client = ApiTokenAuthMiddleware.GetClient(HttpContext);

            if (client == null)
            {
                return Unauthorized(ApiResponse<object>.Fail(
                    StatusCodes.Status401Unauthorized,
                    "当前请求没有通过鉴权（可能未启用鉴权或未携带 token）"));
            }

            return Ok(ApiResponse<object>.Ok(new
            {
                client.ClientId,
                client.Name,
                client.AccessTokenIssuedAt,
                client.AccessTokenExpiresAt,
                Expired = client.IsTokenExpired(DateTimeOffset.UtcNow),
            }));
        }

        /// <summary>全部调用方（不含任何密钥）。</summary>
        [HttpGet("clients")]
        public async Task<ApiResponse<IReadOnlyList<ApiClientDto>>> ListClients(CancellationToken cancellationToken)
            => ApiResponse<IReadOnlyList<ApiClientDto>>.Ok(await _clients.ListAsync(cancellationToken));

        /// <summary>单个调用方（含访问日志里最近一条来源 IP）。</summary>
        [HttpGet("clients/{clientId}")]
        public async Task<ActionResult<ApiResponse<ApiClientDto>>> GetClient(
            string clientId,
            CancellationToken cancellationToken)
        {
            var client = await _clients.FindAsync(clientId, cancellationToken);

            if (client == null)
            {
                return NotFound(ApiResponse<ApiClientDto>.Fail(StatusCodes.Status404NotFound, $"客户端不存在：{clientId}"));
            }

            return Ok(ApiResponse<ApiClientDto>.Ok(client));
        }

        /// <summary>新建调用方（密钥留空则随机生成，明文只返回一次）。</summary>
        [HttpPost("clients")]
        public async Task<ApiResponse<ApiClientSecretDto>> CreateClient(
            [FromBody] CreateApiClientRequest request,
            CancellationToken cancellationToken)
            => ApiResponse<ApiClientSecretDto>.Ok(await _clients.CreateAsync(request, cancellationToken));

        /// <summary>修改调用方（改名 / 备注 / 启用停用 / 改密钥）。</summary>
        [HttpPut("clients/{clientId}")]
        public async Task<ApiResponse<ApiClientSecretDto>> UpdateClient(
            string clientId,
            [FromBody] UpdateApiClientRequest request,
            CancellationToken cancellationToken)
            => ApiResponse<ApiClientSecretDto>.Ok(await _clients.UpdateAsync(clientId, request, cancellationToken));

        /// <summary>删除调用方（同时吊销 token）。</summary>
        [HttpDelete("clients/{clientId}")]
        public async Task<ActionResult<ApiResponse<object?>>> DeleteClient(
            string clientId,
            CancellationToken cancellationToken)
        {
            var removed = await _clients.DeleteAsync(clientId, cancellationToken);

            if (!removed)
            {
                return NotFound(ApiResponse<object?>.Fail(StatusCodes.Status404NotFound, $"客户端不存在：{clientId}"));
            }

            return Ok(ApiResponse<object?>.Ok(null, $"已删除客户端：{clientId}"));
        }

        /// <summary>重置 client_secret（新密钥只返回一次，已签发的 token 不受影响）。</summary>
        [HttpPost("clients/{clientId}/secret")]
        public async Task<ApiResponse<ApiClientSecretDto>> ResetSecret(
            string clientId,
            CancellationToken cancellationToken)
            => ApiResponse<ApiClientSecretDto>.Ok(await _clients.ResetSecretAsync(clientId, cancellationToken));

        /// <summary>管理员直接给对接方签发 token（<c>expiresInMinutes&lt;=0</c> = 用配置默认值）。</summary>
        [HttpPost("clients/{clientId}/token")]
        public async Task<ApiResponse<ApiTokenDto>> IssueToken(
            string clientId,
            [FromQuery] int? expiresInMinutes,
            CancellationToken cancellationToken)
            => ApiResponse<ApiTokenDto>.Ok(await _clients.IssueTokenAsync(clientId, expiresInMinutes, cancellationToken));

        /// <summary>吊销指定客户端当前的 AccessToken。</summary>
        [HttpDelete("clients/{clientId}/token")]
        public async Task<ActionResult<ApiResponse<object?>>> RevokeToken(
            string clientId,
            CancellationToken cancellationToken)
        {
            var revoked = await _clients.RevokeTokenAsync(clientId, cancellationToken);

            if (!revoked)
            {
                return NotFound(ApiResponse<object?>.Fail(StatusCodes.Status404NotFound, $"客户端不存在：{clientId}"));
            }

            return Ok(ApiResponse<object?>.Ok(null, $"已吊销 token：{clientId}"));
        }

        /// <summary>访问日志明细（分页，最新在前）。</summary>
        [HttpGet("access-logs")]
        public async Task<ApiResponse<ApiClientAccessLogPageDto>> AccessLogs(
            [FromQuery] string? clientId,
            [FromQuery] string? ip,
            [FromQuery] DateTimeOffset? from,
            [FromQuery] DateTimeOffset? to,
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 50,
            CancellationToken cancellationToken = default)
            => ApiResponse<ApiClientAccessLogPageDto>.Ok(
                await _clients.ListAccessLogsAsync(clientId, ip, from, to, pageIndex, pageSize, cancellationToken));

        /// <summary>某个客户端的访问日志明细。</summary>
        [HttpGet("clients/{clientId}/access-logs")]
        public async Task<ApiResponse<ApiClientAccessLogPageDto>> ClientAccessLogs(
            string clientId,
            [FromQuery] string? ip,
            [FromQuery] DateTimeOffset? from,
            [FromQuery] DateTimeOffset? to,
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 50,
            CancellationToken cancellationToken = default)
            => ApiResponse<ApiClientAccessLogPageDto>.Ok(
                await _clients.ListAccessLogsAsync(clientId, ip, from, to, pageIndex, pageSize, cancellationToken));

        /// <summary>按来源 IP 汇总（一个 IP 一行：访问条数 + 首末访问时间）。</summary>
        [HttpGet("access-ips")]
        public async Task<ApiResponse<IReadOnlyList<ApiClientAccessIpDto>>> AccessIps(
            [FromQuery] string? clientId,
            [FromQuery] DateTimeOffset? from,
            [FromQuery] DateTimeOffset? to,
            [FromQuery] int limit = 200,
            CancellationToken cancellationToken = default)
            => ApiResponse<IReadOnlyList<ApiClientAccessIpDto>>.Ok(
                await _clients.ListAccessIpsAsync(clientId, from, to, limit, cancellationToken));
    }
}
