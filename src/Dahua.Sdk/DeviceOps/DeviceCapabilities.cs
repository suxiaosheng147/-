using DahuaMachineDocking.WebApi.Options;
using System.Collections.Concurrent;

namespace DahuaMachineDocking.WebApi.DeviceOps
{
    /// <summary>
    /// 设备能力标注（按设备 SN 缓存）。
    ///
    /// <para>
    /// 大华 SDK 没有统一的"能力集查询"接口，因此这里采用
    /// <b>配置标注 + 运行期学习</b>两条来源：
    /// </para>
    /// <list type="number">
    /// <item>配置 <c>Dahua:DeviceOps:UnsupportedCapabilities</c>：现场按型号/设备手工标注；</item>
    /// <item>运行期：某能力调用返回 <see cref="DeviceErrorCode.NotSupported"/> 时自动记录，
    ///       之后同一登录周期内直接快速失败，不再向设备发无效请求。</item>
    /// </list>
    /// <para>
    /// 设备重新上线（<see cref="Reset"/>）会清空学习结果，避免"换了型号还按旧结论跳过"。
    /// </para>
    /// </summary>
    public sealed class DeviceCapabilities
    {
        /// <summary>能力名：人脸下发/删除。</summary>
        public const string Face = "Face";

        /// <summary>能力名：人员门权限。</summary>
        public const string Permission = "Permission";

        /// <summary>能力名：周计划。</summary>
        public const string WeekPlan = "WeekPlan";

        /// <summary>能力名：假日组 + 假日计划。</summary>
        public const string HolidayPlan = "HolidayPlan";

        /// <summary>能力名：设备全量初始化。</summary>
        public const string Init = "Init";

        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _unsupported
            = new(StringComparer.OrdinalIgnoreCase);

        public DeviceCapabilities(DeviceOpsOptions options)
        {
            // 配置里手工标注的先加载
            foreach (var (deviceSn, capabilities) in options.UnsupportedCapabilities)
            {
                foreach (var capability in capabilities)
                {
                    MarkUnsupported(deviceSn, capability);
                }
            }
        }

        /// <summary>该设备的该能力是否已知不支持。</summary>
        public bool IsKnownUnsupported(string? deviceSn, string capability)
            => _unsupported.TryGetValue(Normalize(deviceSn), out var set)
               && set.ContainsKey(capability);

        /// <summary>记录"该设备不支持该能力"（运行期学习）。</summary>
        public void MarkUnsupported(string? deviceSn, string capability)
        {
            if (string.IsNullOrWhiteSpace(capability))
            {
                return;
            }

            var set = _unsupported.GetOrAdd(Normalize(deviceSn), _ => new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase));
            set.TryAdd(capability.Trim(), 0);
        }

        /// <summary>清空某设备的学习结果（设备重新上线时调用）。</summary>
        public void Reset(string? deviceSn) => _unsupported.TryRemove(Normalize(deviceSn), out _);

        /// <summary>对外快照（排障用）。</summary>
        public object Snapshot() => _unsupported
            .Select(pair => new
            {
                deviceSn = pair.Key,
                unsupported = pair.Value.Keys.OrderBy(x => x).ToList(),
            })
            .OrderBy(x => x.deviceSn)
            .ToList();

        private static string Normalize(string? deviceSn)
            => string.IsNullOrWhiteSpace(deviceSn) ? "-" : deviceSn.Trim();
    }
}
