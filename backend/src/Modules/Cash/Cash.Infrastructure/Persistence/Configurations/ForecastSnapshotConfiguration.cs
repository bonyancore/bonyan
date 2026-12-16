using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ForecastSnapshotConfiguration : IEntityTypeConfiguration<ForecastSnapshot>
{
    public void Configure(EntityTypeBuilder<ForecastSnapshot> builder)
    {
        builder.ToTable("forecast_snapshots", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.InputVersion).HasColumnName("input_version").IsRequired();
        builder.Property(x => x.InputFingerprint).HasColumnName("input_fingerprint")
            .HasColumnType("char(64)").HasMaxLength(ForecastSnapshot.InputFingerprintLength).IsRequired();
        builder.Property(x => x.ConsumedDirtyVersion).HasColumnName("consumed_dirty_version").IsRequired(false);
        builder.Property(x => x.LastRefreshedAt).HasColumnName("last_refreshed_at").IsRequired();
        builder.Property(x => x.StartWeek).HasColumnName("start_week").IsRequired();
        builder.Property(x => x.Weeks).HasColumnName("weeks").IsRequired();
        builder.Property(x => x.FloorAmount).HasColumnName("floor_amount")
            .HasColumnType("numeric(18,4)").IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired().IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.ProjectId }).IsUnique()
            .HasDatabaseName("uq_forecast_snapshots_tenant_project");
    }
}
