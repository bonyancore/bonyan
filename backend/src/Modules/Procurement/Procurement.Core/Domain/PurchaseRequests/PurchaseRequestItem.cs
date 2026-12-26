using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.PurchaseRequests;

/// <summary>A requested material and the quantities ordered and received against it.</summary>
public sealed class PurchaseRequestItem : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private PurchaseRequestItem() { } // For EF Core.

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid PurchaseRequestId { get; private set; }
    public Guid? MaterialId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public Guid? CostCodeId { get; private set; }
    public Guid? ZoneId { get; private set; }
    public DateOnly? NeededByDate { get; private set; }
    public decimal? EstimatedUnitPrice { get; private set; }
    public decimal? EstimatedAmount => EstimatedUnitPrice.HasValue
        ? decimal.Round(EstimatedUnitPrice.Value * RequestedQuantity.Amount, 4, MidpointRounding.AwayFromZero)
        : null;
    public const decimal MaximumAmount = 99_999_999_999_999.9999m; // numeric(18,4)
    public string Description { get; private set; } = default!;
    public Quantity RequestedQuantity { get; private set; }
    public Quantity OrderedQuantity { get; private set; }
    public Quantity ReceivedQuantity { get; private set; }
    public PurchaseRequestItemStatus Status { get; private set; }
    public SourcingRoute SourcingRoute { get; private set; }
    public bool IsDuplicate { get; private set; }
    public Guid? DuplicateOfItemId { get; private set; }
    public string? DuplicateReviewNote { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    internal void AttachToRequest(Guid requestId, TenantId tenantId)
    {
        if (PurchaseRequestId != Guid.Empty && PurchaseRequestId != requestId)
            throw new DomainRuleViolation("procurement.purchase_request_item_invalid_transition");

        PurchaseRequestId = requestId;
        TenantId = tenantId;
    }

    public static PurchaseRequestItem Create(
        Guid id,
        Guid? materialId,
        string description,
        Quantity requestedQuantity,
        bool materialSupportsAutoSourcing,
        SourcingRoute? sourcingRoute = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Purchase request item id cannot be empty.", nameof(id));

        if (materialId == Guid.Empty)
            throw new ArgumentException("Material id cannot be empty.", nameof(materialId));

        if (string.IsNullOrWhiteSpace(description))
            throw new DomainRuleViolation("procurement.purchase_request_item_description_required");

        EnsureValidQuantity(requestedQuantity, "procurement.purchase_request_quantity_invalid");
        if (requestedQuantity.Amount <= 0m)
            throw new DomainRuleViolation("procurement.purchase_request_quantity_invalid");

        var route = sourcingRoute ?? (materialSupportsAutoSourcing
            ? SourcingRoute.AutoSourcing
            : SourcingRoute.ManualRfq);
        if (!Enum.IsDefined(route))
            throw new DomainRuleViolation("procurement.sourcing_route_invalid");
        if (materialId is null && route == SourcingRoute.AutoSourcing)
            throw new DomainRuleViolation("procurement.sourcing_route_invalid");

        return new PurchaseRequestItem
        {
            Id = id,
            MaterialId = materialId,
            Description = description.Trim(),
            RequestedQuantity = requestedQuantity,
            OrderedQuantity = Quantity.Zero(requestedQuantity.Unit),
            ReceivedQuantity = Quantity.Zero(requestedQuantity.Unit),
            Status = PurchaseRequestItemStatus.Open,
            SourcingRoute = route
        };
    }

    public static PurchaseRequestItem CreateManual(Guid id, Guid? materialId, string description,
        Quantity requestedQuantity, Guid workPackageId, Guid costCodeId, DateOnly neededByDate,
        decimal? estimatedUnitPrice = null, Guid? zoneId = null, SourcingRoute? sourcingRoute = null)
    {
        if (workPackageId == Guid.Empty || costCodeId == Guid.Empty || neededByDate == default)
            throw new DomainRuleViolation("procurement.purchase_request_line_details_invalid");
        if (zoneId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_line_details_invalid");
        if (!IsPositiveStoredAmount(requestedQuantity.Amount) || requestedQuantity.Unit is not { Length: <= 32 })
            throw new DomainRuleViolation("procurement.purchase_request_quantity_invalid");
        if (estimatedUnitPrice is < 0m or > MaximumAmount ||
            (estimatedUnitPrice.HasValue && decimal.Round(estimatedUnitPrice.Value, 4) != estimatedUnitPrice.Value))
            throw new DomainRuleViolation("procurement.purchase_request_estimate_invalid");

        var line = Create(id, materialId, description, requestedQuantity, materialSupportsAutoSourcing: false, sourcingRoute);
        line.WorkPackageId = workPackageId;
        line.CostCodeId = costCodeId;
        line.ZoneId = zoneId;
        line.NeededByDate = neededByDate;
        line.EstimatedUnitPrice = estimatedUnitPrice is 0m ? null : estimatedUnitPrice;
        if (line.EstimatedAmount is { } estimatedAmount && estimatedAmount is not (> 0m and <= MaximumAmount))
            throw new DomainRuleViolation("procurement.purchase_request_estimate_invalid");
        return line;
    }

    public static PurchaseRequestItem CreateFromSiteRequest(
        Guid id,
        Guid? materialId,
        string description,
        Quantity requestedQuantity,
        Guid workPackageId,
        Guid costCodeId,
        DateOnly neededByDate,
        decimal estimatedUnitPrice,
        Guid? zoneId = null,
        SourcingRoute? sourcingRoute = null)
    {
        if (workPackageId == Guid.Empty || costCodeId == Guid.Empty || neededByDate == default || zoneId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_line_details_invalid");
        if (!IsPositiveStoredAmount(requestedQuantity.Amount) || requestedQuantity.Unit is not { Length: <= 32 })
            throw new DomainRuleViolation("procurement.purchase_request_quantity_invalid");
        if (estimatedUnitPrice < 0m || estimatedUnitPrice > MaximumAmount || decimal.Round(estimatedUnitPrice, 4) != estimatedUnitPrice)
            throw new DomainRuleViolation("procurement.purchase_request_estimate_invalid");

        var line = Create(id, materialId, description, requestedQuantity, materialSupportsAutoSourcing: false, sourcingRoute);
        line.WorkPackageId = workPackageId;
        line.CostCodeId = costCodeId;
        line.ZoneId = zoneId;
        line.NeededByDate = neededByDate;
        line.EstimatedUnitPrice = estimatedUnitPrice == 0m ? null : estimatedUnitPrice;
        if (line.EstimatedAmount is { } estimatedAmount && estimatedAmount is not (> 0m and <= MaximumAmount))
            throw new DomainRuleViolation("procurement.purchase_request_estimate_invalid");
        return line;
    }

    private static bool IsPositiveStoredAmount(decimal amount) =>
        amount is > 0m and <= MaximumAmount && decimal.Round(amount, 4) == amount;

    internal void EnsureCanStartSourcing()
    {
        EnsureStatus(PurchaseRequestItemStatus.Open);
        if (SourcingRoute == global::Construction.Procurement.Core.Domain.PurchaseRequests.SourcingRoute.FrameworkCallOff)
            throw new DomainRuleViolation("procurement.sourcing_route_unsupported");
    }

    internal void StartSourcing()
    {
        EnsureCanStartSourcing();
        Status = PurchaseRequestItemStatus.InSourcing;
    }

    internal void MarkAwaitingReview()
    {
        EnsureStatus(PurchaseRequestItemStatus.InSourcing);
        if (SourcingRoute != global::Construction.Procurement.Core.Domain.PurchaseRequests.SourcingRoute.ManualRfq)
            throw new DomainRuleViolation("procurement.sourcing_route_mismatch", "Only a manual-RFQ line can await quote review.");
        Status = PurchaseRequestItemStatus.AwaitingReview;
    }

    internal void CreatePurchaseOrderDraft()
    {
        if (Status == PurchaseRequestItemStatus.InSourcing &&
            SourcingRoute != global::Construction.Procurement.Core.Domain.PurchaseRequests.SourcingRoute.DirectPo)
            throw new DomainRuleViolation("procurement.sourcing_route_mismatch", "A line in sourcing can create a purchase-order draft only on the direct-PO route.");

        var isDirectPo = Status == PurchaseRequestItemStatus.InSourcing
            && SourcingRoute == global::Construction.Procurement.Core.Domain.PurchaseRequests.SourcingRoute.DirectPo;
        var isReviewed = Status == PurchaseRequestItemStatus.AwaitingReview
            && SourcingRoute == global::Construction.Procurement.Core.Domain.PurchaseRequests.SourcingRoute.ManualRfq;
        var hasRemainingQuantity = Status is PurchaseRequestItemStatus.Ordered or PurchaseRequestItemStatus.PartlyDelivered
            && OrderedQuantity.Amount < RequestedQuantity.Amount;

        if (!isDirectPo && !isReviewed && !hasRemainingQuantity)
            throw new DomainRuleViolation("procurement.purchase_request_item_invalid_transition");

        Status = PurchaseRequestItemStatus.PoDraft;
    }

    internal void RecordOrder(Quantity quantity)
    {
        EnsureStatus(PurchaseRequestItemStatus.PoDraft);
        EnsureSameUnit(quantity, RequestedQuantity);
        if (quantity.Amount <= 0m || OrderedQuantity.Amount + quantity.Amount > RequestedQuantity.Amount)
            throw new DomainRuleViolation("procurement.purchase_request_quantity_invalid");

        OrderedQuantity = OrderedQuantity.Add(quantity);
        Status = ReceivedQuantity.Amount > 0m
            ? PurchaseRequestItemStatus.PartlyDelivered
            : PurchaseRequestItemStatus.Ordered;
    }

    internal void RecordReceipt(Quantity quantity)
    {
        if (Status is not (PurchaseRequestItemStatus.Ordered or PurchaseRequestItemStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_item_invalid_transition");

        EnsureSameUnit(quantity, RequestedQuantity);
        if (quantity.Amount <= 0m || ReceivedQuantity.Amount + quantity.Amount > OrderedQuantity.Amount)
            throw new DomainRuleViolation("procurement.purchase_request_receipt_quantity_invalid");

        ReceivedQuantity = ReceivedQuantity.Add(quantity);
        Status = ReceivedQuantity.Amount >= RequestedQuantity.Amount
            ? PurchaseRequestItemStatus.Delivered
            : PurchaseRequestItemStatus.PartlyDelivered;
    }

    internal void Close()
    {
        EnsureStatus(PurchaseRequestItemStatus.Delivered);
        Status = PurchaseRequestItemStatus.Closed;
    }

    internal void EnsureCanCancel()
    {
        if (OrderedQuantity.Amount > 0m || Status is not (
            PurchaseRequestItemStatus.Open or
            PurchaseRequestItemStatus.InSourcing or
            PurchaseRequestItemStatus.AwaitingReview or
            PurchaseRequestItemStatus.PoDraft))
        {
            throw new DomainRuleViolation("procurement.purchase_request_has_purchase_order");
        }
    }

    internal void Cancel()
    {
        EnsureCanCancel();
        Status = PurchaseRequestItemStatus.Cancelled;
    }

    internal void FlagDuplicate(Guid duplicateOfItemId)
    {
        if (duplicateOfItemId == Guid.Empty || duplicateOfItemId == Id)
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_reference_invalid");

        IsDuplicate = true;
        DuplicateOfItemId = duplicateOfItemId;
        DuplicateReviewNote = null;
    }

    internal void ClearDuplicate(string reviewNote)
    {
        if (!IsDuplicate)
            throw new DomainRuleViolation("procurement.purchase_request_item_not_duplicate");

        if (string.IsNullOrWhiteSpace(reviewNote))
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_review_note_required");

        IsDuplicate = false;
        DuplicateOfItemId = null;
        DuplicateReviewNote = reviewNote.Trim();
    }

    private void EnsureStatus(PurchaseRequestItemStatus expected)
    {
        if (Status != expected)
            throw new DomainRuleViolation("procurement.purchase_request_item_invalid_transition");
    }

    private static void EnsureSameUnit(Quantity quantity, Quantity expected)
    {
        EnsureValidQuantity(quantity, "procurement.purchase_request_quantity_invalid");
        if (!string.Equals(quantity.Unit, expected.Unit, StringComparison.Ordinal))
            throw new DomainRuleViolation("kernel.unit_mismatch");
    }

    private static void EnsureValidQuantity(Quantity quantity, string errorCode)
    {
        if (string.IsNullOrWhiteSpace(quantity.Unit))
            throw new DomainRuleViolation(errorCode);
    }
}
