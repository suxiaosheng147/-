using DahuaMachineDocking.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.Repository.Contexts
{
    /// <summary>
    /// 设备消息任务持久化上下文（SQLite / SQL Server 由配置决定）。
    /// </summary>
    public class DeviceTaskDbContext : DbContext
    {
        public DeviceTaskDbContext(DbContextOptions<DeviceTaskDbContext> options) : base(options)
        {
        }

        /// <summary>
        /// 设备消息任务表
        /// </summary>
        public DbSet<DeviceTask> DeviceTasks => Set<DeviceTask>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<DeviceTask>();

            entity.ToTable("DeviceTasks");
            entity.HasKey(x => x.TaskId);

            entity.Property(x => x.TaskId).HasMaxLength(64);
            entity.Property(x => x.DeviceSn).HasMaxLength(128).IsRequired();

            // 枚举以字符串落库，便于直接查询与阅读
            entity.Property(x => x.TaskType).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);

            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.Property(x => x.Source).HasMaxLength(64);
            entity.Property(x => x.Description).HasMaxLength(512);

            // 队列模式回执字段（KrPlatformReceiptJob 按 ReceiptState 扫描待回执任务）
            entity.Property(x => x.ReceiptState).HasMaxLength(16);
            entity.Property(x => x.ReceiptBatchId).HasMaxLength(64);
            entity.Property(x => x.ReceiptChannel).HasMaxLength(32);

            entity.HasIndex(x => x.DeviceSn);
            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
            entity.HasIndex(x => new { x.ReceiptState, x.ReceiptNextAttemptAt });
            entity.HasIndex(x => x.ReceiptBatchId);
        }
    }
}
