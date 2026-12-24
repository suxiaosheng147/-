using DahuaMachineDocking.Repository.Entities;
using DahuaMachineDocking.Repository.Repositories;
using System.Collections.Concurrent;

namespace DahuaMachineDocking.WebApi.Services.Auth
{
    /// <summary>
    /// 接口调用方与 AccessToken 管理（密钥库 Sqlite / MySql / SqlServer）。
    ///
    /// <para>
    /// 三个秘密都不存明文：<c>client_secret</c> 存 PBKDF2，AccessToken 存 SHA-256。
    /// 同一个 client 只保留一个有效 token：重新换取 / 管理员签发 / 停用都会让旧 token 立即失效，
    /// 并清掉本进程内的校验缓存。
    /// </para>
    /// <para>
    /// 数据存取委托 <see cref="IApiClientRepository"/>；本类负责密钥哈希、token 缓存与访问写入限流。
    /// </para>
    /// </summary>
    public sealed class ApiClientService
    {
        private sealed record CacheEntry(ApiClient Client, DateTimeOffset ExpiresAt);

        private readonly IApiClientRepository _clients;
        private readonly ApiAuthOptions _options;
        private readonly ILogger<ApiClientService> _logger;

        private readonly ConcurrentDictionary<string, CacheEntry> _tokenCache = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, DateTimeOffset> _lastAccessWrites = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, DateTimeOffset> _logWrites = new(StringComparer.OrdinalIgnoreCase);

        private int _schemaReady;
        private long _lastLogSweepUtcTicks;

        public ApiClientService(
            IApiClientRepository clients,
            ApiAuthOptions options,
            ILogger<ApiClientService> logger)
        {
            _clients = clients;
            _options = options;
            _logger = logger;
        }

        /// <summary>鉴权是否启用。</summary>
        public bool IsEnabled => _options.Enabled;

        /// <summary>密钥库是否就绪。</summary>
        public bool IsSchemaReady => Volatile.Read(ref _schemaReady) == 1;

        /// <summary>密钥库错误。</summary>
        public string? SchemaError { get; private set; }

        /// <summary>建库建表。</summary>
        public async Task<bool> EnsureCreatedAsync(CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                return false;
            }

            try
            {
                await _clients.EnsureSchemaAsync(ct);

                Interlocked.Exchange(ref _schemaReady, 1);
                SchemaError = null;
                LogHelper.Info($"鉴权库已就绪：{_options.ResolveProvider()} / {_options.TableName}");
                return true;
            }
            catch (Exception ex)
            {
                SchemaError = ex.Message;
                Interlocked.Exchange(ref _schemaReady, 0);
                _logger.LogError(ex, "鉴权库初始化失败");
                LogHelper.Error("鉴权库初始化失败：", ex);
                return false;
            }
        }

        /// <summary>表为空时补一条默认客户端；返回自动生成的密钥（未生成则为 null）。</summary>
        public async Task<string?> SeedDefaultClientAsync(CancellationToken ct = default)
        {
            if (!IsEnabled || !_options.SeedDefaultClient)
            {
                return null;
            }

            if (await _clients.AnyAsync(ct))
            {
                return null;
            }

            var secret = string.IsNullOrWhiteSpace(_options.SeedClientSecret)
                ? ApiSecretHasher.GenerateSecret()
                : _options.SeedClientSecret.Trim();

            var now = DateTimeOffset.Now;

            await _clients.AddAsync(new ApiClient
            {
                ClientId = string.IsNullOrWhiteSpace(_options.SeedClientId) ? "dahua-acs" : _options.SeedClientId.Trim(),
                ClientSecretHash = ApiSecretHasher.HashSecret(secret),
                Name = _options.SeedClientName ?? string.Empty,
                Enabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            }, ct);

            return string.IsNullOrWhiteSpace(_options.SeedClientSecret) ? secret : null;
        }

        /// <summary>用 client_id / client_secret 换取 token。</summary>
        public async Task<ApiTokenDto> ExchangeTokenAsync(ExchangeTokenRequest request, CancellationToken ct = default)
        {
            if (!IsEnabled)
            {
                throw new DahuaApiException("接口鉴权未启用（Dahua:ApiAuth:Enabled=false）", StatusCodes.Status400BadRequest);
            }

            var clientId = (request.ClientId ?? string.Empty).Trim();
            var secret = request.ClientSecret ?? string.Empty;

            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(secret))
            {
                throw new DahuaApiException("client_id 与 client_secret 必填", StatusCodes.Status400BadRequest);
            }

            var token = string.Empty;
            ApiClient? client = null;
            DateTimeOffset issuedAt = default;
            DateTimeOffset? expiresAt = null;

            await _clients.UpdateClientAsync(clientId, found =>
            {
                client = found;
                if (client == null || !client.Enabled || !ApiSecretHasher.VerifySecret(secret, client.ClientSecretHash))
                {
                    return 0;
                }

                var applied = ApplyNewToken(client, request.ExpiresInMinutes);
                token = applied.Token;
                issuedAt = applied.IssuedAt;
                expiresAt = applied.ExpiresAt;
                return 0;
            }, ct);

            if (client == null || !client.Enabled || !ApiSecretHasher.VerifySecret(secret, client.ClientSecretHash))
            {
                throw new DahuaApiException(
                    "client_id 或 client_secret 不正确，或客户端已停用",
                    StatusCodes.Status401Unauthorized,
                    StatusCodes.Status401Unauthorized);
            }

            InvalidateCacheForClient(client.ClientId);

            return ToTokenDto(client, token, issuedAt, expiresAt);
        }

        /// <summary>校验请求携带的 token；有效返回调用方，否则返回 null（并记录访问）。</summary>
        public async Task<ApiClient?> AuthenticateAsync(
            string token,
            string? ip,
            string? method,
            string? path,
            CancellationToken ct = default)
        {
            var tokenHash = ApiSecretHasher.HashToken(token);
            var now = DateTimeOffset.Now;

            if (_options.CacheSeconds > 0 && _tokenCache.TryGetValue(tokenHash, out var cached))
            {
                if (cached.ExpiresAt > now && cached.Client.Enabled && !cached.Client.IsTokenExpired(now))
                {
                    await RecordAccessAsync(cached.Client, ip, method, path, ct);
                    return cached.Client;
                }

                _tokenCache.TryRemove(tokenHash, out _);
            }

            var client = await _clients.FindByTokenHashAsync(tokenHash, ct);

            if (client == null || !client.Enabled || !client.IsTokenValid(now))
            {
                return null;
            }

            if (_options.CacheSeconds > 0)
            {
                var expiresAt = now.AddSeconds(_options.CacheSeconds);

                if (client.AccessTokenExpiresAt is { } tokenExpires && tokenExpires < expiresAt)
                {
                    expiresAt = tokenExpires;
                }

                _tokenCache[tokenHash] = new CacheEntry(client, expiresAt);
            }

            await RecordAccessAsync(client, ip, method, path, ct);

            return client;
        }

        /// <summary>管理员给指定客户端签发（覆盖）token；<paramref name="lifetimeMinutes"/> 为 null 用配置默认值。</summary>
        public async Task<ApiTokenDto> IssueTokenAsync(string clientId, int? lifetimeMinutes, CancellationToken ct = default)
        {
            var token = string.Empty;
            ApiClient? client = null;
            DateTimeOffset issuedAt = default;
            DateTimeOffset? expiresAt = null;

            await _clients.UpdateClientAsync(clientId, found =>
            {
                client = RequireEntity(found, clientId);
                var applied = ApplyNewToken(client, lifetimeMinutes);
                token = applied.Token;
                issuedAt = applied.IssuedAt;
                expiresAt = applied.ExpiresAt;
                return 0;
            }, ct);

            InvalidateCacheForClient(client.ClientId);

            return ToTokenDto(client, token, issuedAt, expiresAt);
        }

        /// <summary>吊销指定客户端的 token。</summary>
        public async Task<bool> RevokeTokenAsync(string clientId, CancellationToken ct = default)
        {
            var found = await _clients.UpdateClientAsync(clientId, client =>
            {
                if (client == null)
                {
                    return false;
                }

                client.AccessTokenHash = null;
                client.AccessTokenIssuedAt = null;
                client.AccessTokenExpiresAt = null;
                client.UpdatedAt = DateTimeOffset.Now;
                return true;
            }, ct);

            if (found)
            {
                InvalidateCacheForClient(clientId);
            }

            return found;
        }

        /// <summary>列出全部调用方。</summary>
        public async Task<IReadOnlyList<ApiClientDto>> ListAsync(CancellationToken ct = default)
        {
            var clients = await _clients.ListAsync(ct);
            var lastIps = await _clients.QueryLastAccessIpsAsync(
                clients.Select(c => c.ClientId).ToList(), ct);

            return clients
                .Select(c => ToDto(c, lastIps.GetValueOrDefault(c.ClientId)))
                .ToList();
        }

        /// <summary>查询单个调用方；不存在返回 null。</summary>
        public async Task<ApiClientDto?> FindAsync(string clientId, CancellationToken ct = default)
        {
            var client = await _clients.FindByClientIdAsync(clientId, ct);

            if (client == null)
            {
                return null;
            }

            var lastIps = await _clients.QueryLastAccessIpsAsync(new List<string> { client.ClientId }, ct);

            return ToDto(client, lastIps.GetValueOrDefault(client.ClientId));
        }

        /// <summary>新建调用方（密钥留空则随机生成，明文只返回一次）。</summary>
        public async Task<ApiClientSecretDto> CreateAsync(CreateApiClientRequest request, CancellationToken ct = default)
        {
            var clientId = string.IsNullOrWhiteSpace(request.ClientId)
                ? ApiSecretHasher.GenerateClientId()
                : request.ClientId.Trim();

            if (await _clients.FindByClientIdAsync(clientId, ct) != null)
            {
                throw new DahuaApiException($"client_id 已存在：{clientId}", StatusCodes.Status400BadRequest);
            }

            var secret = string.IsNullOrWhiteSpace(request.ClientSecret)
                ? ApiSecretHasher.GenerateSecret()
                : request.ClientSecret.Trim();

            var now = DateTimeOffset.Now;

            var client = new ApiClient
            {
                ClientId = clientId,
                ClientSecretHash = ApiSecretHasher.HashSecret(secret),
                Name = request.Name ?? clientId,
                Remark = request.Remark,
                Enabled = request.Enabled ?? true,
                CreatedAt = now,
                UpdatedAt = now,
            };

            await _clients.AddAsync(client, ct);

            return new ApiClientSecretDto { Client = ToDto(client, null), ClientSecret = secret };
        }

        /// <summary>修改调用方（只改传入字段；改了密钥则返回新明文）。</summary>
        public async Task<ApiClientSecretDto> UpdateAsync(string clientId, UpdateApiClientRequest request, CancellationToken ct = default)
        {
            string? plainSecret = null;
            ApiClientDto? dto = null;

            await _clients.UpdateClientAsync(clientId, client =>
            {
                client = RequireEntity(client, clientId);

                if (request.Name != null) client.Name = request.Name;
                if (request.Remark != null) client.Remark = request.Remark;
                if (request.Enabled.HasValue) client.Enabled = request.Enabled.Value;

                if (!string.IsNullOrWhiteSpace(request.ClientSecret))
                {
                    plainSecret = request.ClientSecret.Trim();
                    client.ClientSecretHash = ApiSecretHasher.HashSecret(plainSecret);
                }

                client.UpdatedAt = DateTimeOffset.Now;
                dto = ToDto(client, null);
                return 0;
            }, ct);

            InvalidateCacheForClient(clientId);

            return new ApiClientSecretDto { Client = dto!, ClientSecret = plainSecret };
        }

        /// <summary>删除调用方（同时吊销 token）。</summary>
        public async Task<bool> DeleteAsync(string clientId, CancellationToken ct = default)
        {
            var removed = await _clients.DeleteAsync(clientId, ct);
            if (removed)
            {
                InvalidateCacheForClient(clientId);
            }

            return removed;
        }

        /// <summary>重置 client_secret（旧密钥立即失效，已签发 token 不受影响）。</summary>
        public async Task<ApiClientSecretDto> ResetSecretAsync(string clientId, CancellationToken ct = default)
        {
            ApiClientSecretDto? result = null;

            await _clients.UpdateClientAsync(clientId, client =>
            {
                client = RequireEntity(client, clientId);

                var secret = ApiSecretHasher.GenerateSecret();
                client.ClientSecretHash = ApiSecretHasher.HashSecret(secret);
                client.UpdatedAt = DateTimeOffset.Now;

                result = new ApiClientSecretDto { Client = ToDto(client, null), ClientSecret = secret };
                return 0;
            }, ct);

            return result!;
        }

        /// <summary>访问日志明细（分页，最新在前）。</summary>
        public Task<ApiClientAccessLogPageDto> ListAccessLogsAsync(
            string? clientId,
            string? ip,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int pageIndex,
            int pageSize,
            CancellationToken ct = default)
            => _clients.QueryAccessLogsAsync(clientId, ip, from, to, pageIndex, pageSize, ct);

        /// <summary>按来源 IP 汇总（一个 IP 一行）。</summary>
        public Task<IReadOnlyList<ApiClientAccessIpDto>> ListAccessIpsAsync(
            string? clientId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int limit = 200,
            CancellationToken ct = default)
            => _clients.QueryAccessIpsAsync(clientId, from, to, limit, ct);

        #region 内部实现

        private static ApiClient RequireEntity(ApiClient? client, string clientId)
            => client ?? throw new DahuaApiException($"客户端不存在：{clientId}", StatusCodes.Status404NotFound, 404);

        private (string Token, DateTimeOffset IssuedAt, DateTimeOffset? ExpiresAt) ApplyNewToken(
            ApiClient client,
            int? requestedMinutes)
        {
            var token = ApiSecretHasher.GenerateToken();
            var now = DateTimeOffset.Now;
            var lifetime = ResolveLifetimeMinutes(requestedMinutes);

            client.AccessTokenHash = ApiSecretHasher.HashToken(token);
            client.AccessTokenIssuedAt = now;
            client.AccessTokenExpiresAt = lifetime <= 0 ? null : now.AddMinutes(lifetime);
            client.UpdatedAt = now;

            return (token, now, client.AccessTokenExpiresAt);
        }

        /// <summary>
        /// 有效期的实际取值：调用方只能缩短、不能超过服务端配置；
        /// 服务端配置 <c>&lt;=0</c> 时不限制（管理员可用 0 签发永不过期的 token）。
        /// </summary>
        private int ResolveLifetimeMinutes(int? requestedMinutes)
        {
            var server = _options.TokenLifetimeMinutes;

            if (server <= 0)
            {
                return requestedMinutes is > 0 ? requestedMinutes.Value : 0;
            }

            return requestedMinutes is > 0
                ? Math.Min(requestedMinutes.Value, server)
                : server;
        }

        private static ApiTokenDto ToTokenDto(
            ApiClient client,
            string token,
            DateTimeOffset issuedAt,
            DateTimeOffset? expiresAt)
            => new()
            {
                AccessToken = token,
                TokenType = "Bearer",
                ClientId = client.ClientId,
                Name = client.Name,
                ExpiresIn = expiresAt.HasValue ? (int)Math.Max((expiresAt.Value - issuedAt).TotalSeconds, 0) : null,
                ExpiresAt = expiresAt,
                IssuedAt = issuedAt,
            };

        private static ApiClientDto ToDto(ApiClient client, string? lastAccessIp)
            => new()
            {
                Id = client.Id,
                ClientId = client.ClientId,
                Name = client.Name,
                Remark = client.Remark,
                Enabled = client.Enabled,
                HasAccessToken = client.HasToken,
                AccessTokenValid = client.Enabled && client.IsTokenValid(DateTimeOffset.Now),
                AccessTokenExpiresAt = client.AccessTokenExpiresAt,
                LastAccessAt = client.LastAccessAt,
                AccessCount = client.AccessCount,
                LastAccessIp = lastAccessIp,
                CreatedAt = client.CreatedAt,
                UpdatedAt = client.UpdatedAt,
            };

        private async Task RecordAccessAsync(
            ApiClient client,
            string? ip,
            string? method,
            string? path,
            CancellationToken ct)
        {
            var now = DateTimeOffset.Now;

            var writeLastAccess = _options.RecordLastAccess
                                  && ShouldWrite(_lastAccessWrites, client.ClientId, now, TimeSpan.FromMinutes(1));

            var writeLog = _options.AccessLogEnabled
                           && ShouldWrite(_logWrites, $"{client.ClientId}|{ip}", now,
                               TimeSpan.FromSeconds(Math.Max(_options.AccessLogIntervalSeconds, 1)));

            var sweep = _options.AccessLogEnabled && ShouldSweepLogs(now);

            if (!writeLastAccess && !writeLog && !sweep)
            {
                return;
            }

            try
            {
                await _clients.RecordAccessAsync(
                    client.Id, client.ClientId, ip, method, path, now,
                    writeLastAccess, writeLog, sweep, _options.AccessLogRetentionDays, ct);
            }
            catch (Exception ex)
            {
                // 访问统计失败不影响鉴权结果
                _logger.LogDebug(ex, "更新访问统计失败（client={ClientId}）", client.ClientId);
            }
        }

        private static bool ShouldWrite(
            ConcurrentDictionary<string, DateTimeOffset> map,
            string key,
            DateTimeOffset now,
            TimeSpan interval)
        {
            if (map.TryGetValue(key, out var last) && now - last < interval)
            {
                return false;
            }

            map[key] = now;
            return true;
        }

        private bool ShouldSweepLogs(DateTimeOffset now)
        {
            var intervalTicks = TimeSpan.FromHours(Math.Max(_options.AccessLogSweepHours, 1)).Ticks;
            var last = Interlocked.Read(ref _lastLogSweepUtcTicks);

            if (last != 0 && now.UtcTicks - last < intervalTicks)
            {
                return false;
            }

            return Interlocked.CompareExchange(ref _lastLogSweepUtcTicks, now.UtcTicks, last) == last;
        }

        /// <summary>按客户端精确清缓存（签发 / 吊销 / 停用 / 改密钥 / 删除时调用）。</summary>
        private void InvalidateCacheForClient(string clientId)
        {
            foreach (var pair in _tokenCache)
            {
                if (string.Equals(pair.Value.Client.ClientId, clientId, StringComparison.OrdinalIgnoreCase))
                {
                    _tokenCache.TryRemove(pair.Key, out _);
                }
            }
        }

        #endregion
    }
}
