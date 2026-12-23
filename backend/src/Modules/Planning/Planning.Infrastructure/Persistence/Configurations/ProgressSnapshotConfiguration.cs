using Construction.Planning.Core.Domain.Progress;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class ProgressSnapshotConfiguration : IEntityTypeConfiguration<ProgressSnapshot>
{
    public void Configure(EntityTypeBuilder<ProgressSnapshot> b)
    {
        b.ToTable("progress_snapshots", PlanningDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_progress_snapshot_planned_pct",
                "planned_pct IS NULL OR (planned_pct BETWEEN 0 AND 100)");
            table.HasCheckConstraint("ck_progress_snapshot_reported_pct", "reported_pct BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_progress_snapshot_verified_pct", "verified_pct BETWEEN 0 AND 100");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.PlannedPct).HasColumnType("numeric(7,4)");
        b.Property(x => x.ReportedPct).HasColumnType("numeric(7,4)");
        b.Property(x => x.VerifiedPct).HasColumnType("numeric(7,4)");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.SnapshotDate }).IsUnique()
            .HasDatabaseName("ux_progress_snapshots_tenant_project_date");
    }
}
