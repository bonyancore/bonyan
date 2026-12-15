using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ForecastDirtyStateConfiguration : IEntityTypeConfiguration<ForecastDirtyState>
{
    public void Configure(EntityTypeBuilder<ForecastDirtyState> builder)
    {
        builder.ToTable("forecast_dirty_state", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.DirtySince).HasColumnName("dirty_since").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").IsRequired().HasMaxLength(100);
        builder.Property(x => x.Version).HasColumnName("version").IsRequired().IsConcurrencyToken();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ProjectId }).IsUnique()
            .HasDatabaseName("uq_forecast_dirty_state_tenant_project");
    }
}
