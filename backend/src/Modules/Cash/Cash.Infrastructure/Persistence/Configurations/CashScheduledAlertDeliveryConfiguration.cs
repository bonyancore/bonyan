using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashScheduledAlertDeliveryConfiguration : IEntityTypeConfiguration<CashScheduledAlertDelivery>
{
    public void Configure(EntityTypeBuilder<CashScheduledAlertDelivery> builder)
    {
        builder.ToTable("scheduled_alert_deliveries", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.AlertType).HasColumnName("alert_type").HasMaxLength(64).IsRequired();
        builder.Property(x => x.EntityId).HasColumnName("entity_id").IsRequired();
        builder.Property(x => x.AlertDate).HasColumnName("alert_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.AlertType, x.EntityId, x.AlertDate })
            .IsUnique()
            .HasDatabaseName("ux_scheduled_alert_deliveries_tenant_type_entity_date");

        builder.HasIndex(x => new { x.TenantId, x.AlertDate })
            .HasDatabaseName("ix_scheduled_alert_deliveries_tenant_date");
    }
}
