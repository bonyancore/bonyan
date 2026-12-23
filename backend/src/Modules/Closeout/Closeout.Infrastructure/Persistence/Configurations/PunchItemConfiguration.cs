using Construction.Closeout.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Closeout.Infrastructure.Persistence.Configurations;

internal sealed class PunchItemConfiguration : IEntityTypeConfiguration<PunchItem>
{
    public void Configure(EntityTypeBuilder<PunchItem> b)
    {
        b.ToTable("punch_items", CloseoutDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_punch_items_severity", "severity IN ('low','medium','high')");
            table.HasCheckConstraint("ck_punch_items_phase", "phase IN ('pre_handover','dlp','final_inspection')");
            table.HasCheckConstraint("ck_punch_items_status", "status IN ('open','closed')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.PunchNo).HasMaxLength(40).IsRequired();
        b.Property(x => x.Title).HasMaxLength(300).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000);
        b.Property(x => x.Severity).HasMaxLength(16).IsRequired();
        b.Property(x => x.Phase).HasMaxLength(32).IsRequired();
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.ClosureKind).HasMaxLength(32);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.PunchNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Phase, x.Status });
    }
}
