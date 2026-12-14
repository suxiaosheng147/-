using DahuaMachineDocking.WebApi.Models.EventStore;
using DahuaMachineDocking.WebApi.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Data.EventStore
{
    /// <summary>
    /// 门禁事件库的 EF Core 上下文（Sqlite / MySql / SqlServer 共用同一份实体定义）。
    ///
    /// <para>
    /// 时间字段统一转成 <b>UTC ticks（long）</b> 存储：
    /// SQLite 没有原生 DateTimeOffset，MySQL 又受时区/精度影响，转 ticks 后三库行为一致，
    /// 且记录的是绝对时刻；读出时按 <c>Dahua:Time:TimeZone</c>（默认北京时间）还原偏移，便于现场阅读。
    /// </para>
    /// </summary>
    public sealed class AcsEventDbContext : DbContext
    {
        private readonly ValueConverter<DateTimeOffset, long> _dateTimeOffsetConverter;

        private readonly ValueConverter<DateTimeOffset?, long?> _nullableDateTimeOffsetConverter;

        private readonly AcsEventStoreOptions _options;

        public AcsEventDbContext(
            DbContextOptions<AcsEventDbContext> options,
            IOptions<AcsEventStoreOptions> storeOptions,
            IOptions<DahuaTimeOptions> timeOptions)
            : base(options)
        {
            _options = storeOptions.Value;

            var offset = timeOptions.Value.ResolveOffset();

            _dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero).ToOffset(offset));

            _nullableDateTimeOffsetConverter = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.UtcTicks : null,
                v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero).ToOffset(offset) : null);
        }

        /// <summary>门禁事件表。</summary>
        public DbSet<AcsEventRecord> Events => Set<AcsEventRecord>();

        /// <summary>抓拍事件暂存表（SDK 回调落库、后台派发消费）。</summary>
        public DbSet<SnapPendingEvent> SnapPendingEvents => Set<SnapPendingEvent>();

        /// <summary>表名（配置可覆盖）。</summary>
        public string TableName => string.IsNullOrWhiteSpace(_options.TableName) ? "AcsEvents" : _options.TableName.Trim();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var tableName = TableName;
            var evt = modelBuilder.Entity<AcsEventRecord>();

            evt.ToTable(tableName);
            evt.HasKey(e => e.Id);
            evt.Property(e => e.Id).ValueGeneratedOnAdd();

            evt.Property(e => e.DedupKey).HasMaxLength(200).IsRequired();
            evt.Property(e => e.DedupHash).HasMaxLength(64).IsRequired();
            evt.Property(e => e.DeviceId).HasMaxLength(128).IsRequired();
            evt.Property(e => e.Source).HasMaxLength(32).IsRequired();
            evt.Property(e => e.EventSerialNo).HasMaxLength(128);
            evt.Property(e => e.EventType).HasMaxLength(64);

            // 大华设备原始字段
            evt.Property(e => e.ChannelName).HasMaxLength(128);
            evt.Property(e => e.CardNo).HasMaxLength(64);
            evt.Property(e => e.ReaderId).HasMaxLength(64);
            evt.Property(e => e.UserId).HasMaxLength(128);
            evt.Property(e => e.SnapUrl).HasMaxLength(512);

            evt.Property(e => e.PayloadFormat).HasMaxLength(16).IsRequired();
            evt.Property(e => e.PictureUrl).HasMaxLength(512);
            evt.Property(e => e.QueueProvider).HasMaxLength(32);
            evt.Property(e => e.QueueMessageId).HasMaxLength(128);

            // 报文原文 / 转发报文 / 图片文件名清单：按大字段处理
            evt.Property(e => e.Payload);
            evt.Property(e => e.ForwardPayload);
            evt.Property(e => e.PictureFileNames);

            evt.Property(e => e.EventTime).HasConversion(_dateTimeOffsetConverter).IsRequired();
            evt.Property(e => e.ReceivedAt).HasConversion(_dateTimeOffsetConverter).IsRequired();
            evt.Property(e => e.EnqueuedAt).HasConversion(_dateTimeOffsetConverter).IsRequired();
            evt.Property(e => e.StoredAt).HasConversion(_dateTimeOffsetConverter).IsRequired();
            evt.Property(e => e.UtcTime).HasConversion(_nullableDateTimeOffsetConverter);
            evt.Property(e => e.RealUtcTime).HasConversion(_nullableDateTimeOffsetConverter);

            // 幂等关键：去重键哈希唯一
            evt.HasIndex(e => e.DedupHash).IsUnique().HasDatabaseName($"UX_{tableName}_DedupHash");

            evt.HasIndex(e => e.EventTime).HasDatabaseName($"IX_{tableName}_EventTime");
            evt.HasIndex(e => e.ReceivedAt).HasDatabaseName($"IX_{tableName}_ReceivedAt");
            evt.HasIndex(e => new { e.DeviceId, e.EventTime }).HasDatabaseName($"IX_{tableName}_Device_EventTime");
            evt.HasIndex(e => e.ChannelId).HasDatabaseName($"IX_{tableName}_ChannelId");
            evt.HasIndex(e => e.OpenMethod).HasDatabaseName($"IX_{tableName}_OpenMethod");
            evt.HasIndex(e => e.Status).HasDatabaseName($"IX_{tableName}_Status");
            evt.HasIndex(e => e.UserId).HasDatabaseName($"IX_{tableName}_UserId");
            evt.HasIndex(e => e.CardNo).HasDatabaseName($"IX_{tableName}_CardNo");
            evt.HasIndex(e => e.ErrorCode).HasDatabaseName($"IX_{tableName}_ErrorCode");

            // 抓拍暂存表：表名固定（与事件表同库），派发按 (Status, Id) 取待处理记录
            var pending = modelBuilder.Entity<SnapPendingEvent>();

            pending.ToTable(SnapPendingTableName);
            pending.HasKey(e => e.Id);
            pending.Property(e => e.Id).ValueGeneratedOnAdd();

            pending.Property(e => e.DeviceId).HasMaxLength(128).IsRequired();
            pending.Property(e => e.InfoJson).IsRequired();
            pending.Property(e => e.PicturePath).HasMaxLength(512);
            pending.Property(e => e.Status).HasMaxLength(16).IsRequired();
            pending.Property(e => e.ErrorMessage).HasMaxLength(2000);
            pending.Property(e => e.ResultPicturePath).HasMaxLength(512);
            pending.Property(e => e.EventsJson);

            pending.Property(e => e.ReceivedAt).HasConversion(_dateTimeOffsetConverter).IsRequired();
            pending.Property(e => e.DispatchedAt).HasConversion(_nullableDateTimeOffsetConverter);

            pending.HasIndex(e => new { e.Status, e.Id }).HasDatabaseName($"IX_{SnapPendingTableName}_Status_Id");
            pending.HasIndex(e => e.ReceivedAt).HasDatabaseName($"IX_{SnapPendingTableName}_ReceivedAt");
        }

        /// <summary>抓拍暂存表名（固定，不跟随 <c>AcsEvents</c> 的自定义表名）。</summary>
        public const string SnapPendingTableName = "SnapPendingEvents";
    }
}
