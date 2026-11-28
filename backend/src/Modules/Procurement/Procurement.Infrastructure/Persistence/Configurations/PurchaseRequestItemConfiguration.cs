using Construction.Procurement.Core.Domain.PurchaseRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

internal sealed class PurchaseRequestItemConfiguration : IEntityTypeConfiguration<PurchaseRequestItem>
{
    public void Configure(EntityTypeBuilder<PurchaseRequestItem> builder)
    {
        builder.ToTable("purchase_request_items", table =>
        {
            table.HasCheckConstraint("ck_purchase_request_items_quantity_amount", "quantity_amount > 0");
            table.HasCheckConstraint(
                "ck_purchase_request_items_quantity_unit",
                "length(trim(quantity_unit)) between 1 and 20");
            table.HasCheckConstraint(
                "ck_purchase_request_items_ordered_quantity",
                "ordered_quantity >= 0 and (ordered_quantity <= quantity_amount or over_order_reason is not null)");
            table.HasCheckConstraint(
                "ck_purchase_request_items_delivered_quantity",
                "delivered_quantity >= 0 and (delivered_quantity <= ordered_quantity or over_delivery_reason is not null)");
            table.HasCheckConstraint(
                "ck_purchase_request_items_status",
                "status in ('open', 'in_sourcing', 'awaiting_review', 'po_draft', 'ordered', 'partly_delivered', 'delivered', 'closed', 'cancelled')");
            table.HasCheckConstraint(
                "ck_purchase_request_items_route",
                "route is null or route in ('auto_sourcing', 'manual_rfq', 'direct_po', 'framework_call_off')");
        });

        builder.HasKey(item => item.Id);
        builder.HasAlternateKey(item => new { item.TenantId, item.Id });
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.PurchaseRequestId).IsRequired();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(500).IsRequired();
        builder.Property(item => item.MaterialId).HasColumnName("material_id");
        builder.Property(item => item.MaterialAutoSourcingEnabled).HasColumnName("material_auto_sourcing_enabled").HasDefaultValue(false).IsRequired();
        builder.Property(item => item.Route)
            .HasColumnName("route")
            .HasConversion(
                route => route.HasValue ? ToRouteCode(route.Value) : null,
                route => route is null ? null : FromRouteCode(route))
            .HasMaxLength(32);
        builder.Property(item => item.Status)
            .HasColumnName("status")
            .HasConversion(
                status => ToStatusCode(status),
                status => FromStatusCode(status))
            .HasMaxLength(32)
            .HasDefaultValue(PurchaseRequestLineStatus.Open)
            .IsRequired();
        builder.Property(item => item.BudgetCheckResult)
            .HasColumnName("budget_check_result")
            .HasConversion(
                result => ToBudgetResultCode(result),
                result => FromBudgetResultCode(result))
            .HasMaxLength(24)
            .HasDefaultValue(PurchaseRequestBudgetResult.NotChecked)
            .IsRequired();
        builder.Property(item => item.BudgetReason).HasMaxLength(1000).HasColumnName("budget_reason");
        builder.Property(item => item.DuplicateOfLineId).HasColumnName("duplicate_of_line_id");
        builder.Property(item => item.DuplicateClearNote).HasMaxLength(1000).HasColumnName("duplicate_clear_note");
        builder.Property(item => item.RouteChangeReason).HasMaxLength(1000).HasColumnName("route_change_reason");
        builder.Property(item => item.OverOrderReason).HasMaxLength(1000).HasColumnName("over_order_reason");
        builder.Property(item => item.OverDeliveryReason).HasMaxLength(1000).HasColumnName("over_delivery_reason");
        builder.Ignore(item => item.Quantity);
        builder.Ignore(item => item.RemainingQuantity);
        builder.Ignore(item => item.HasIssuedPurchaseOrder);

        builder.Property(item => item.QuantityAmount)
            .HasField("_quantityAmount")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("quantity_amount")
            .HasColumnType("numeric(18,4)")
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(item => item.QuantityUnit)
            .HasField("_quantityUnit")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("quantity_unit")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(item => item.OrderedQuantity)
            .HasField("_orderedQuantity")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("ordered_quantity")
            .HasColumnType("numeric(18,4)")
            .HasDefaultValue(0m)
            .IsRequired();
        builder.Property(item => item.DeliveredQuantity)
            .HasField("_deliveredQuantity")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("delivered_quantity")
            .HasColumnType("numeric(18,4)")
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(item => item.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.CreatedBy).HasColumnType("uuid");
        builder.Property(item => item.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.UpdatedBy).HasColumnType("uuid");
    }

    private static string ToRouteCode(PurchaseRequestRoute route) => route switch
    {
        PurchaseRequestRoute.AutoSourcing => "auto_sourcing",
        PurchaseRequestRoute.ManualRfq => "manual_rfq",
        PurchaseRequestRoute.DirectPo => "direct_po",
        PurchaseRequestRoute.FrameworkCallOff => "framework_call_off",
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, null),
    };

    private static PurchaseRequestRoute FromRouteCode(string route) => route switch
    {
        "auto_sourcing" => PurchaseRequestRoute.AutoSourcing,
        "manual_rfq" => PurchaseRequestRoute.ManualRfq,
        "direct_po" => PurchaseRequestRoute.DirectPo,
        "framework_call_off" => PurchaseRequestRoute.FrameworkCallOff,
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, null),
    };

    private static string ToStatusCode(PurchaseRequestLineStatus status) => status switch
    {
        PurchaseRequestLineStatus.InSourcing => "in_sourcing",
        PurchaseRequestLineStatus.AwaitingReview => "awaiting_review",
        PurchaseRequestLineStatus.PoDraft => "po_draft",
        PurchaseRequestLineStatus.PartlyDelivered => "partly_delivered",
        _ => status.ToString().ToLowerInvariant(),
    };

    private static PurchaseRequestLineStatus FromStatusCode(string status) => status switch
    {
        "in_sourcing" => PurchaseRequestLineStatus.InSourcing,
        "awaiting_review" => PurchaseRequestLineStatus.AwaitingReview,
        "po_draft" => PurchaseRequestLineStatus.PoDraft,
        "partly_delivered" => PurchaseRequestLineStatus.PartlyDelivered,
        _ => Enum.Parse<PurchaseRequestLineStatus>(status, ignoreCase: true),
    };

    private static string ToBudgetResultCode(PurchaseRequestBudgetResult result) => result switch
    {
        PurchaseRequestBudgetResult.SoftOverrun => "soft_overrun",
        PurchaseRequestBudgetResult.HardBlock => "hard_block",
        PurchaseRequestBudgetResult.NoBudget => "no_budget",
        PurchaseRequestBudgetResult.NotChecked => "not_checked",
        _ => result.ToString().ToLowerInvariant(),
    };

    private static PurchaseRequestBudgetResult FromBudgetResultCode(string result) => result switch
    {
        "soft_overrun" => PurchaseRequestBudgetResult.SoftOverrun,
        "hard_block" => PurchaseRequestBudgetResult.HardBlock,
        "no_budget" => PurchaseRequestBudgetResult.NoBudget,
        "not_checked" => PurchaseRequestBudgetResult.NotChecked,
        _ => Enum.Parse<PurchaseRequestBudgetResult>(result, ignoreCase: true),
    };
}
