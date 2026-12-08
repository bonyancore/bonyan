using Construction.Procurement.Core.Domain.PurchaseRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseRequestItemConfiguration : IEntityTypeConfiguration<PurchaseRequestItem>
{
    public void Configure(EntityTypeBuilder<PurchaseRequestItem> builder)
    {
        builder.ToTable("purchase_request_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_purchase_request_lines_requested_quantity", "requested_quantity > 0");
            table.HasCheckConstraint("ck_purchase_request_lines_ordered_quantity", "ordered_quantity >= 0");
            table.HasCheckConstraint("ck_purchase_request_lines_received_quantity", "received_quantity >= 0");
            table.HasCheckConstraint(
                "ck_purchase_request_lines_estimated_unit_price",
                "estimated_unit_price IS NULL OR estimated_unit_price > 0");
            table.HasCheckConstraint(
                "ck_purchase_request_lines_status",
                "status IN ('open', 'in_sourcing', 'awaiting_review', 'po_draft', 'ordered', 'partly_delivered', 'delivered', 'closed', 'cancelled')");
            table.HasCheckConstraint(
                "ck_purchase_request_lines_sourcing_route",
                "sourcing_route IN ('auto_sourcing', 'manual_rfq', 'direct_po', 'framework_call_off')");
        });

        builder.HasKey(item => new { item.TenantId, item.PurchaseRequestId, item.Id });
        builder.HasAlternateKey(item => new { item.TenantId, item.Id })
            .HasName("ak_purchase_request_lines_tenant_id_id");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.PurchaseRequestId).IsRequired();
        builder.Property(item => item.MaterialId);
        builder.Property(item => item.WorkPackageId);
        builder.Property(item => item.CostCodeId);
        builder.Property(item => item.ZoneId);
        builder.Property(item => item.NeededByDate);
        builder.Property(item => item.EstimatedUnitPrice).HasPrecision(18, 4);
        builder.Ignore(item => item.EstimatedAmount);
        builder.Property(item => item.Description).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion(new EnumToSnakeCaseConverter<PurchaseRequestItemStatus>())
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(item => item.SourcingRoute)
            .HasConversion(new EnumToSnakeCaseConverter<SourcingRoute>())
            .HasMaxLength(32)
            .IsRequired();

        builder.ComplexProperty(item => item.RequestedQuantity, quantity =>
        {
            quantity.Property(value => value.Amount)
                .HasColumnName("requested_quantity")
                .HasPrecision(18, 4)
                .IsRequired();
            quantity.Property(value => value.Unit)
                .HasColumnName("requested_unit_code")
                .HasMaxLength(32)
                .IsRequired();
        });
        builder.ComplexProperty(item => item.OrderedQuantity, quantity =>
        {
            quantity.Property(value => value.Amount)
                .HasColumnName("ordered_quantity")
                .HasPrecision(18, 4)
                .IsRequired();
            quantity.Property(value => value.Unit)
                .HasColumnName("ordered_unit_code")
                .HasMaxLength(32)
                .IsRequired();
        });
        builder.ComplexProperty(item => item.ReceivedQuantity, quantity =>
        {
            quantity.Property(value => value.Amount)
                .HasColumnName("received_quantity")
                .HasPrecision(18, 4)
                .IsRequired();
            quantity.Property(value => value.Unit)
                .HasColumnName("received_unit_code")
                .HasMaxLength(32)
                .IsRequired();
        });

        builder.Property(item => item.IsDuplicate).IsRequired();
        builder.Property(item => item.DuplicateOfItemId);
        builder.Property(item => item.DuplicateReviewNote);
        builder.Property(item => item.CreatedAt).IsRequired();
        builder.Property(item => item.CreatedBy);
        builder.Property(item => item.UpdatedAt).IsRequired();
        builder.Property(item => item.UpdatedBy);

        builder.HasOne<PurchaseRequestItem>()
            .WithMany()
            .HasForeignKey(item => new { item.TenantId, item.DuplicateOfItemId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id })
            .HasConstraintName("fk_purchase_request_lines_duplicate_source")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => new { item.TenantId, item.MaterialId })
            .HasDatabaseName("ix_purchase_request_lines_tenant_material");
        builder.HasIndex(item => new { item.TenantId, item.WorkPackageId, item.CreatedAt })
            .HasDatabaseName("ix_purchase_request_lines_tenant_work_package_created");
        builder.HasIndex(item => new { item.TenantId, item.DuplicateOfItemId })
            .HasDatabaseName("ix_purchase_request_lines_tenant_duplicate_of_item");
        builder.HasIndex(item => new { item.TenantId, item.PurchaseRequestId, item.Status })
            .HasDatabaseName("ix_purchase_request_lines_tenant_request_status");
    }
}
