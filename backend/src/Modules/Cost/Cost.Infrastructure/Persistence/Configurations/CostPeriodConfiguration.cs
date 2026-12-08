using Construction.Cost.Core.Domain.Periods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class CostPeriodConfiguration : IEntityTypeConfiguration<CostPeriod>
{
    public void Configure(EntityTypeBuilder<CostPeriod> b)
    {
        b.ToTable("cost_periods", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.Year).IsRequired();
        b.Property(x => x.Month).IsRequired();

        b.Property(x => x.Status)
            .HasConversion(
                status => status.ToWireName(),
                value => CostPeriodStatusNames.Parse(value))
            .HasMaxLength(20)
            .IsRequired();

        b.Property(x => x.PreparedBy);
        b.Property(x => x.PreparedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.ClosedBy);
        b.Property(x => x.ClosedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.ReopenedBy);
        b.Property(x => x.ReopenedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.ReopenReason);
        b.Property(x => x.SnapshotVersion).IsRequired();

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("UpdatedBy");

        // One period per project per month; this is what makes get-or-create safe under concurrency.
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Year, x.Month })
            .IsUnique()
            .HasDatabaseName("ux_cost_periods_tenant_project_month");

        // "The latest closed period" is a hot read for the reopen-order rule.
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status, x.Year, x.Month })
            .HasDatabaseName("ix_cost_periods_tenant_project_status_month");

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_cost_periods_status",
                "status IN ('open','closed','reopened')");
            t.HasCheckConstraint("ck_cost_periods_month", "month BETWEEN 1 AND 12");
            t.HasCheckConstraint("ck_cost_periods_year", "year BETWEEN 1 AND 9999");
            t.HasCheckConstraint("ck_cost_periods_snapshot_version", "snapshot_version >= 0");
        });
    }
}
