using Construction.Cost.Core.Domain.EarnedValue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class VerifiedProgressPointConfiguration : IEntityTypeConfiguration<VerifiedProgressPoint>
{
    public void Configure(EntityTypeBuilder<VerifiedProgressPoint> b)
    {
        b.ToTable("wp_progress_points", CostDbContext.Schema, table =>
        {
            table.HasCheckConstraint(
                "ck_wp_progress_points_version",
                "version >= 1");
            table.HasCheckConstraint(
                "ck_wp_progress_points_percentage",
                "percentage BETWEEN 0 AND 100");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.WorkPackageId).IsRequired();
        b.Property(x => x.ActivityId).IsRequired();
        b.Property(x => x.ProgressRecordId).IsRequired();
        b.Property(x => x.Version).IsRequired();
        b.Property(x => x.AsOfDate).HasColumnType("date").IsRequired();
        b.Property(x => x.Percentage).HasPrecision(9, 4).IsRequired();
        b.Property(x => x.EventId).IsRequired();
        b.Property(x => x.SupersedesProgressRecordId);
        b.Property(x => x.OccurredAt).HasColumnType("timestamp with time zone").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.WorkPackageId, x.AsOfDate })
            .HasDatabaseName("ix_wp_progress_points_tenant_wp_as_of_date");
        b.HasIndex(x => new { x.TenantId, x.ProgressRecordId, x.Version })
            .IsUnique()
            .HasDatabaseName("ux_wp_progress_points_tenant_record_version");
        b.HasIndex(x => new { x.TenantId, x.EventId })
            .IsUnique()
            .HasDatabaseName("ux_wp_progress_points_tenant_event");
    }
}
