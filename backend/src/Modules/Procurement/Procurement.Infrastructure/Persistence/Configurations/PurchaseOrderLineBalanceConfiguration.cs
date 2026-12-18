using Construction.Procurement.Core.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseOrderLineBalanceConfiguration : IEntityTypeConfiguration<PurchaseOrderLineBalance>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLineBalance> builder)
    {
        builder.ToTable("purchase_order_line_balances", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_purchase_order_line_balances_amounts",
                "ordered_qty > 0 AND ordered_amount >= 0 AND received_qty >= 0 AND invoiced_qty >= 0 AND received_amount >= 0 AND invoiced_amount >= 0 AND paid_amount >= 0");
        });
        builder.HasKey(balance => new { balance.TenantId, balance.PurchaseOrderLineId }).HasName("pk_purchase_order_line_balances");
        builder.Property(balance => balance.TenantId).IsRequired();
        builder.Property(balance => balance.PurchaseOrderLineId).ValueGeneratedNever();
        builder.Property(balance => balance.PurchaseOrderId).IsRequired();
        builder.Property(balance => balance.ProjectId).IsRequired();
        builder.Property(balance => balance.SupplierId).IsRequired();
        builder.Property(balance => balance.PurchaseOrderVersionId).IsRequired();
        builder.Property(balance => balance.LineNo).IsRequired();
        builder.Property(balance => balance.Currency).HasMaxLength(8).IsRequired();
        builder.Property(balance => balance.OrderedQty).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.ReceivedQty).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.InvoicedQty).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.OrderedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.ReceivedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.InvoicedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.PaidAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(balance => balance.UpdatedAt).IsRequired();
        builder.Ignore(balance => balance.RemainingQty);
        builder.Ignore(balance => balance.UninvoicedQty);
        builder.Ignore(balance => balance.UnpaidAmount);
        builder.HasOne<PurchaseOrder>().WithMany()
            .HasForeignKey(balance => new { balance.TenantId, balance.PurchaseOrderId })
            .HasPrincipalKey(order => new { order.TenantId, order.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(balance => new { balance.TenantId, balance.PurchaseOrderId })
            .HasDatabaseName("ix_procurement_po_line_balances_tenant_po");
        builder.HasIndex(balance => new { balance.TenantId, balance.ProjectId, balance.SupplierId })
            .HasDatabaseName("ix_procurement_po_line_balances_tenant_project_supplier");
    }
}
