using DahuaMachineDocking.WebApi.Options;
using Experimental.System.Messaging;
using System.Text;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 报警转发投递器：把同一条 JSON 报文发到所有配置目标（MSMQ 私有队列 / HTTP 接口）。
    ///
    /// <para>
    /// <b>失败语义</b>：逐个目标投递，<b>单个目标失败不影响其它目标</b>，最后统一返回失败明细。
    /// 事件此时已入库，调用方只记失败统计与告警（可由下游按 <c>eventId</c> 幂等补发），
    /// 不像参考实现那样重投整条消息 —— 重投会让已成功的目标再收一次。
    /// </para>
    /// </summary>
    public sealed class AlarmForwardDispatcher
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<AlarmForwardDispatcher> _logger;

        public AlarmForwardDispatcher(
            IHttpClientFactory httpClientFactory,
            ILogger<AlarmForwardDispatcher> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        /// <summary>
        /// 投递到全部目标。返回失败的目标说明（空 = 全部成功）。
        /// </summary>
        public async Task<IReadOnlyList<string>> SendAsync(
            IReadOnlyList<AlarmForwardTargetRule> targets,
            string payload,
            CancellationToken ct = default)
        {
            var failures = new List<string>();

            foreach (var target in targets)
            {
                try
                {
                    if (target.Kind == AlarmForwardTargetKind.Http)
                    {
                        await SendHttpAsync(target, payload, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        SendMsmq(target, payload);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var message = $"{target.Describe()}：{ex.GetBaseException().Message}";
                    failures.Add(message);
                    _logger.LogWarning(ex, "报警转发目标投递失败：{Target}", target.Describe());
                }
            }

            return failures;
        }

        /// <summary>投递到 MSMQ（队列不存在时自动创建，与事件队列后端的约定一致）。</summary>
        private void SendMsmq(AlarmForwardTargetRule target, string payload)
        {
            string path = target.Address;
            MessageQueue queue;

            if (MessageQueue.Exists(path))
            {
                queue = new MessageQueue(path);
            }
            else
            {
                queue = MessageQueue.Create(path, transactional: false);
                _logger.LogInformation("已创建报警转发目标队列：{Path}", path);
            }

            using (queue)
            {
                // 与事件队列后端保持一致：消息体按字符串发送
                queue.Formatter = new XmlMessageFormatter(new[] { typeof(string) });
                queue.Send(payload);
            }
        }

        /// <summary>
        /// 投递到 HTTP 目标：与 MSMQ 完全相同的 JSON 作为请求体，非 2xx 视为失败。
        /// </summary>
        private async Task SendHttpAsync(AlarmForwardTargetRule target, string payload, CancellationToken ct)
        {
            using var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(Math.Max(target.TimeoutSeconds, 1));

            using var request = new HttpRequestMessage(new HttpMethod(target.Method), target.Address)
            {
                Content = new StringContent(payload, Encoding.UTF8, target.ContentType),
            };

            foreach (var (name, value) in target.Headers)
            {
                if (string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    continue; // Content-Type 已由 StringContent 指定
                }

                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await client.SendAsync(request, ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            }
        }
    }

    /// <summary>解析后的转发目标（配置 → 运行期，避免每次投递都解析配置）。</summary>
    public sealed record AlarmForwardTargetRule(
        AlarmForwardTargetKind Kind,
        string Address,
        string Method,
        int TimeoutSeconds,
        string ContentType,
        IReadOnlyDictionary<string, string> Headers,
        string? Name)
    {
        /// <summary>日志用的目标描述。</summary>
        public string Describe()
            => string.IsNullOrWhiteSpace(Name) ? $"{Kind}({Address})" : $"{Name}({Address})";
    }
}
