using Construction.Procurement.Core.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseOrderDeliverySlotConfiguration : IEntityTypeConfiguration<PurchaseOrderDeliverySlot>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderDeliverySlot> builder)
    {
        builder.ToTable("purchase_order_delivery_slots", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_purchase_order_delivery_slots_values", "planned_quantity > 0");
        });
        builder.HasKey(slot => new { slot.TenantId, slot.PurchaseOrderLineId, slot.Id });
        builder.Property(slot => slot.Id).ValueGeneratedNever();
        builder.Property(slot => slot.TenantId).IsRequired();
        builder.Property(slot => slot.PurchaseOrderLineId).IsRequired();
        builder.Property(slot => slot.PlannedDate).IsRequired();
        builder.Property(slot => slot.PlannedQuantity).HasPrecision(18, 4).IsRequired();
    }
}
