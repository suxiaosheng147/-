using DahuaMachineDocking.Repository.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.Repository.Contexts
{
    /// <summary>
    /// 鉴权库的 EF Core 上下文（Sqlite / MySql / SqlServer 共用同一份实体定义）。
    ///
    /// 与任务库、事件库各自独立选库；默认落 <c>./storage/dahua-auth.db</c>。
    /// 时间同样按 UTC ticks 存储，读出按 <c>Dahua:Time:TimeZone</c> 还原。
    /// </summary>
    public sealed class ApiAuthDbContext : DbContext
    {
        private readonly ValueConverter<DateTimeOffset, long> _dateTimeOffsetConverter;

        private readonly ValueConverter<DateTimeOffset?, long?> _nullableDateTimeOffsetConverter;

        private readonly ApiAuthOptions _options;

        public ApiAuthDbContext(
            DbContextOptions<ApiAuthDbContext> options,
            IOptions<ApiAuthOptions> authOptions,
            IOptions<DahuaTimeOptions> timeOptions)
            : base(options)
        {
            _options = authOptions.Value;

            var offset = timeOptions.Value.ResolveOffset();

            _dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
                v => v.UtcTicks,
                v => new DateTimeOffset(v, TimeSpan.Zero).ToOffset(offset));

            _nullableDateTimeOffsetConverter = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.UtcTicks : null,
                v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero).ToOffset(offset) : null);
        }

        /// <summary>调用方表。</summary>
        public DbSet<ApiClient> ApiClients => Set<ApiClient>();

        /// <summary>访问日志表。</summary>
        public DbSet<ApiClientAccessLog> AccessLogs => Set<ApiClientAccessLog>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var tableName = string.IsNullOrWhiteSpace(_options.TableName) ? "ApiClients" : _options.TableName.Trim();
            var logTableName = string.IsNullOrWhiteSpace(_options.AccessLogTableName)
                ? "ApiClientAccessLogs"
                : _options.AccessLogTableName.Trim();

            var client = modelBuilder.Entity<ApiClient>();

            client.ToTable(tableName);
            client.HasKey(c => c.Id);
            client.Property(c => c.Id).ValueGeneratedOnAdd();

            client.Property(c => c.ClientId).HasMaxLength(64).IsRequired();
            client.Property(c => c.ClientSecretHash).HasMaxLength(256).IsRequired();
            client.Property(c => c.AccessTokenHash).HasMaxLength(128);
            client.Property(c => c.Name).HasMaxLength(128);
            client.Property(c => c.Remark).HasMaxLength(512);

            client.Property(c => c.CreatedAt).HasConversion(_dateTimeOffsetConverter).IsRequired();
            client.Property(c => c.UpdatedAt).HasConversion(_dateTimeOffsetConverter).IsRequired();
            client.Property(c => c.AccessTokenIssuedAt).HasConversion(_nullableDateTimeOffsetConverter);
            client.Property(c => c.AccessTokenExpiresAt).HasConversion(_nullableDateTimeOffsetConverter);
            client.Property(c => c.LastAccessAt).HasConversion(_nullableDateTimeOffsetConverter);

            client.HasIndex(c => c.ClientId).IsUnique().HasDatabaseName($"UX_{tableName}_ClientId");
            client.HasIndex(c => c.AccessTokenHash).HasDatabaseName($"IX_{tableName}_AccessTokenHash");

            var log = modelBuilder.Entity<ApiClientAccessLog>();

            log.ToTable(logTableName);
            log.HasKey(l => l.Id);
            log.Property(l => l.Id).ValueGeneratedOnAdd();

            log.Property(l => l.ApiClientId).IsRequired();
            log.Property(l => l.ClientId).HasMaxLength(64).IsRequired();
            log.Property(l => l.Ip).HasMaxLength(64);
            log.Property(l => l.Method).HasMaxLength(16);
            log.Property(l => l.Path).HasMaxLength(512);
            log.Property(l => l.AccessedAt).HasConversion(_dateTimeOffsetConverter).IsRequired();

            log.HasIndex(l => new { l.ClientId, l.AccessedAt }).HasDatabaseName($"IX_{logTableName}_Client_Time");
            log.HasIndex(l => new { l.ClientId, l.Ip }).HasDatabaseName($"IX_{logTableName}_Client_Ip");
            log.HasIndex(l => l.AccessedAt).HasDatabaseName($"IX_{logTableName}_AccessedAt");
        }
    }
}
