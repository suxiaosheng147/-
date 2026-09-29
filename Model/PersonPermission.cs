namespace DaHuaMachineDocking
{
    /// <summary>
    /// 人员在设备上的门权限。
    ///
    /// 索引均指设备侧的配置下标：
    /// - <see cref="Doors"/> → CFG_CMD_ACCESS_EVENT 配置的数组下标
    /// - <see cref="TimeSections"/> → CFG_ACCESS_TIMESCHEDULE_INFO 的数组下标
    /// - <see cref="SpecialDays"/> → NET_EM_CFG_ACCESSCTL_SPECIALDAYS_SCHEDULE 的下标
    /// </summary>
    public class PersonPermission
    {
        /// <summary>平台人员ID（用于拼装设备侧 userID）</summary>
        public int PersonId { get; set; }

        /// <summary>人员姓名（留空时由服务层读取设备上的现有姓名，避免覆盖丢失）</summary>
        public string? Name { get; set; }

        /// <summary>有权限的门序号</summary>
        public List<int> Doors { get; set; } = new();

        /// <summary>有权限的开门时段索引</summary>
        public List<int> TimeSections { get; set; } = new();

        /// <summary>假日计划索引</summary>
        public List<int> SpecialDays { get; set; } = new();

        /// <summary>拥有首卡权限的门序号（为空表示不启用首卡权限）</summary>
        public List<int> FirstEnterDoors { get; set; } = new();

        /// <summary>有效期开始（为空则取当前时间）</summary>
        public DateTime? ValidBeginTime { get; set; }

        /// <summary>有效期结束（为空则取当前时间 +30 年）</summary>
        public DateTime? ValidEndTime { get; set; }
    }
}
