using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ForecastSettingConfiguration : IEntityTypeConfiguration<ForecastSetting>
{
    public void Configure(EntityTypeBuilder<ForecastSetting> builder)
    {
        builder.ToTable("forecast_settings", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.OpeningBalanceAmount).HasColumnName("opening_balance_amount")
            .HasColumnType("numeric(18,4)").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency")
            .HasColumnType("char(3)").HasMaxLength(3).IsRequired();
        builder.Property(x => x.OpeningBalanceDate).HasColumnName("opening_balance_date").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired().IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.ProjectId }).IsUnique()
            .HasDatabaseName("uq_forecast_settings_tenant_project");
    }
}
