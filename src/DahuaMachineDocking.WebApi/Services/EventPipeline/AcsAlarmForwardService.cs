using DahuaMachineDocking.WebApi.Options;

namespace DahuaMachineDocking.WebApi.Services.EventPipeline
{
    /// <summary>
    /// 报警转发（消费端、事件成功入库之后执行）：按 <c>AlarmForward</c> 配置判定"哪些事件要转发"，
    /// 再投递到配置的全部目标（MSMQ 私有队列 / HTTP 接口，可混用多个）。
    ///
    /// <para>
    /// 判定规则：
    /// <list type="bullet">
    /// <item>认证失败（设备 <c>bStatus=false</c>）：只入库、不转发；</item>
    /// <item><c>OpenMethods</c>（大华 <c>emOpenMethod</c> 码值，留空 = 全部）：命中才转发；</item>
    /// <item><c>RequirePictureForFace</c>（默认 <c>true</c>）：人脸类必须带有效图片才转发；</item>
    /// <item>其余事件照常入库、不外发。</item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>目标</b>：只投 <c>AlarmForward:Targets</c>；该列表留空时事件只入库、不外发
    /// </para>
    /// <para>
    /// <b>失败语义</b>：事件已入库，单个目标投递失败只记失败统计与告警，不重投
    /// （多目标场景重投会让已成功的目标重复收），下游可按 <c>eventId</c> 幂等补发。
    /// </para>
    /// </summary>
    public sealed class AcsAlarmForwardService
    {
        private static readonly IReadOnlyDictionary<string, string> EmptyHeaders = new Dictionary<string, string>();

        private readonly AlarmForwardDispatcher _dispatcher;
        private readonly AcsEventPipelineStats _stats;
        private readonly ILogger<AcsAlarmForwardService> _logger;

        private readonly bool _enabled;
        private readonly bool _requirePictureForFace;
        private readonly HashSet<int> _openMethods;
        private readonly IReadOnlyList<AlarmForwardTargetRule> _targets;

        public AcsAlarmForwardService(
            AlarmForwardOptions options,
            AlarmForwardDispatcher dispatcher,
            AcsEventPipelineStats stats,
            ILogger<AcsAlarmForwardService> logger)
        {
            _dispatcher = dispatcher;
            _stats = stats;
            _logger = logger;

            _enabled = options.IsEnabled;
            _requirePictureForFace = options.RequirePictureForFace;
            _openMethods = (options.OpenMethods ?? []).Where(method => method > 0).ToHashSet();
            _targets = ResolveTargets(options);

            if (!_enabled)
            {
                LogHelper.Info("报警转发已关闭（AlarmForward:Enabled=false）：事件照常入库，不外发");
            }
            else if (_targets.Count == 0)
            {
                LogHelper.Info("报警转发未配置 AlarmForward:Targets：事件只入库、不外发");
            }
            else
            {
                string methods = _openMethods.Count == 0
                    ? "全部"
                    : string.Join("/", _openMethods.OrderBy(m => m).Select(m => AccessControlOpenMethods.Describe(m) ?? $"0x{m:X2}"));

                LogHelper.Info(
                    $"报警转发已启用：{_targets.Count} 个目标（{string.Join(", ", _targets.Select(t => t.Describe()))}）" +
                    $"，开门方式 {methods}，人脸要求有图 {_requirePictureForFace}");
            }
        }

        /// <summary>转发一条事件，返回处理结果（成功 / 按规则跳过 / 投递失败）。</summary>
        public async Task<ForwardOutcome> ForwardAsync(AcsEventEnvelope envelope, CancellationToken ct = default)
        {
            if (!_enabled || string.IsNullOrWhiteSpace(envelope.ForwardPayload))
            {
                _stats.IncForwardSkipped();
                return ForwardOutcome.Skipped;
            }

            // 认证失败（设备 bStatus=false）只入库、不推送下游；对账 / 手工补录通道没有该字段（null），不受限制
            if (envelope.Result == false)
            {
                _stats.IncForwardSkipped();
                _logger.LogDebug("报警转发跳过认证失败事件：{EventSerialNo}", envelope.EventSerialNo);
                return ForwardOutcome.Skipped;
            }

            int attempts = 0;
            bool anySuccess = false;

            // ① 配置化多目标（MSMQ / HTTP）：按大华开门方式白名单过滤
            if (_targets.Count > 0)
            {
                if (ShouldForward(envelope, out var skipReason))
                {
                    attempts++;

                    var failures = await _dispatcher.SendAsync(_targets, envelope.ForwardPayload!, ct);

                    if (failures.Count == 0)
                    {
                        anySuccess = true;
                    }
                    else
                    {
                        _logger.LogWarning(
                            "报警转发失败 {Failed}/{Total} 个目标（{EventSerialNo}，可按下游 eventId 幂等补发）：{Failures}",
                            failures.Count,
                            _targets.Count,
                            envelope.EventSerialNo,
                            string.Join("；", failures));
                    }
                }
                else
                {
                    _logger.LogDebug("报警转发跳过配置目标（{Reason}）：{EventSerialNo}", skipReason, envelope.EventSerialNo);
                }
            }

            if (attempts == 0)
            {
                _stats.IncForwardSkipped();
                return ForwardOutcome.Skipped;
            }

            if (anySuccess)
            {
                _stats.IncForwarded();
                return ForwardOutcome.Forwarded;
            }

            _stats.IncForwardFailed();
            return ForwardOutcome.Failed;
        }

        /// <summary>
        /// 按大华开门方式（<c>emOpenMethod</c>）白名单判定是否转发：
        /// 留空 = 不限制；对账 / 手工补录没有该字段时跳过配置目标（只入库）。
        /// </summary>
        private bool ShouldForward(AcsEventEnvelope envelope, out string skipReason)
        {
            skipReason = string.Empty;

            // 只用 emOpenMethod：Minor 现在语义是"成功=开门方式 / 失败=错误码"，
            // 拿它兜底会把失败事件的错误码误当成开门方式，故不再使用。
            int? openMethod = envelope.OpenMethod;

            if (openMethod is not { } method)
            {
                skipReason = "事件没有开门方式";
                return false;
            }

            if (_openMethods.Count > 0 && !_openMethods.Contains(method))
            {
                skipReason = $"开门方式 {AccessControlOpenMethods.Describe(method) ?? $"0x{method:X2}"} 不在转发范围";
                return false;
            }

            // 人脸类必须带有效图片（无图的人脸事件只入库、不外发）
            if (_requirePictureForFace &&
                AccessControlOpenMethods.IsFace(method) &&
                string.IsNullOrWhiteSpace(envelope.PictureFileName))
            {
                skipReason = $"开门方式 {AccessControlOpenMethods.Describe(method) ?? "人脸"} 无图片";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 解析投递目标：只认 <c>AlarmForward:Targets</c>（可多个，MSMQ / HTTP 混用，
        /// 按 <see cref="AlarmForwardTarget.Type"/> 或地址前缀判断类型）。
        /// </summary>
        private IReadOnlyList<AlarmForwardTargetRule> ResolveTargets(AlarmForwardOptions options)
        {
            var targets = new List<AlarmForwardTargetRule>();

            if (options.Targets is not { Count: > 0 } configured)
            {
                return targets;
            }

            foreach (var target in configured)
            {
                if (target is null || !target.Enabled)
                {
                    continue;
                }

                var address = target.Address?.Trim();

                if (string.IsNullOrEmpty(address))
                {
                    _logger.LogWarning("AlarmForward:Targets 里有目标（Name={Name}）没配 Address，已跳过", target.Name);
                    continue;
                }

                targets.Add(new AlarmForwardTargetRule(
                    Kind: target.Type ?? InferTargetKind(address),
                    Address: address,
                    Method: string.IsNullOrWhiteSpace(target.Method) ? "POST" : target.Method.Trim(),
                    TimeoutSeconds: target.TimeoutSeconds > 0 ? target.TimeoutSeconds : 5,
                    ContentType: string.IsNullOrWhiteSpace(target.ContentType) ? "application/json" : target.ContentType.Trim(),
                    Headers: ToHeaderDictionary(target.Headers),
                    Name: string.IsNullOrWhiteSpace(target.Name) ? null : target.Name.Trim()));
            }

            if (targets.Count == 0)
            {
                _logger.LogWarning("AlarmForward:Targets 里的目标全部无效或被禁用，报警事件不会外发");
            }

            return targets;
        }

        /// <summary>没配 <see cref="AlarmForwardTarget.Type"/> 时按地址判断：http(s):// → HTTP，其余按 MSMQ。</summary>
        private static AlarmForwardTargetKind InferTargetKind(string address)
            => address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? AlarmForwardTargetKind.Http
                : AlarmForwardTargetKind.Msmq;

        private static IReadOnlyDictionary<string, string> ToHeaderDictionary(Dictionary<string, string>? headers)
        {
            if (headers is null || headers.Count == 0)
            {
                return EmptyHeaders;
            }

            var copy = new Dictionary<string, string>(headers.Count, StringComparer.OrdinalIgnoreCase);

            foreach (var (name, value) in headers)
            {
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(value))
                {
                    copy[name.Trim()] = value.Trim();
                }
            }

            return copy;
        }
    }

    /// <summary>单条事件的转发处理结果。</summary>
    public enum ForwardOutcome
    {
        /// <summary>成功送达至少一个目标。</summary>
        Forwarded,

        /// <summary>按规则跳过（未启用 / 认证失败 / 无开门方式 / 不在白名单 / 无图等），不是故障。</summary>
        Skipped,

        /// <summary>尝试投递但没有目标成功。</summary>
        Failed,
    }
}
