namespace DahuaMachineDocking.Sdk.DeviceOps
{
    /// <summary>门禁时段（底座设备协议约定，供 DevicePolicy 时间解析使用）</summary>
    public class Time
    {
        public int startHour { get; set; }
        public int startMin { get; set; }
        public int endHour { get; set; }
        public int endMin { get; set; }
    }
}
