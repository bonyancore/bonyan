using Construction.Cost.Core.Domain.Periods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

/// <summary>
/// The close snapshot: one row per close of a period, append-only. Re-closing writes a new row with
/// the next <c>snapshot_version</c>, so an earlier snapshot is never overwritten (spec 08 §5.4).
/// </summary>
internal sealed class PeriodSnapshotConfiguration : IEntityTypeConfiguration<PeriodSnapshot>
{
    public void Configure(EntityTypeBuilder<PeriodSnapshot> b)
    {
        b.ToTable("period_snapshots", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.PeriodId).IsRequired();
        b.Property(x => x.SnapshotVersion).IsRequired();
        b.Property(x => x.ClosedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.ClosedBy).IsRequired();
        b.Property(x => x.Totals).HasColumnType("jsonb");

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("UpdatedBy");

        // One snapshot per period version; a second close at the same version is a bug, not a row.
        b.HasIndex(x => new { x.TenantId, x.PeriodId, x.SnapshotVersion })
            .IsUnique()
            .HasDatabaseName("ux_period_snapshots_tenant_period_version");

        b.ToTable(t => t.HasCheckConstraint("ck_period_snapshots_version", "snapshot_version >= 1"));
    }
}
