using DahuaMachineDocking.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace DahuaMachineDocking.Repository.Contexts
{
    /// <summary>
    /// KrSetting 平台回执库（独立于设备任务库，仅供 KR 平台链路使用）。
    /// 物理存储由 <c>Platform:KrSetting:ReceiptStore</c> 单独配置，不与 <see cref="DeviceTaskDbContext"/> 共用。
    /// </summary>
    public sealed class KrReceiptDbContext : DbContext
    {
        public KrReceiptDbContext(DbContextOptions<KrReceiptDbContext> options) : base(options)
        {
        }

        public DbSet<KrPlatformReceipt> KrPlatformReceipts => Set<KrPlatformReceipt>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<KrPlatformReceipt>();

            entity.ToTable("KrPlatformReceipts");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasMaxLength(64);
            entity.Property(x => x.TaskId).HasMaxLength(64).IsRequired();
            entity.Property(x => x.BatchId).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ProviderId).HasMaxLength(64);
            entity.Property(x => x.Channel).HasMaxLength(32).IsRequired();
            entity.Property(x => x.DedupKey).HasMaxLength(256);
            entity.Property(x => x.State).HasMaxLength(16).IsRequired();

            entity.HasIndex(x => x.TaskId).IsUnique();
            // 在途去重：同一命令指纹只允许一条未回执的登记；终态释放 DedupKey
            entity.HasIndex(x => x.DedupKey).IsUnique();
            entity.HasIndex(x => new { x.State, x.NextAttemptAt });
            entity.HasIndex(x => x.BatchId);
        }
    }
}
