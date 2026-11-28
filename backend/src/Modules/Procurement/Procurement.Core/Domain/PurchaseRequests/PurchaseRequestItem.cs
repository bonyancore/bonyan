using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.PurchaseRequests;

public sealed class PurchaseRequestItem : ITenantScopedEntity, IAuditableEntity
{
    private decimal _quantityAmount;
    private string _quantityUnit = string.Empty;
    private decimal _orderedQuantity;
    private decimal _deliveredQuantity;

    private PurchaseRequestItem() { }

    public PurchaseRequestItem(
        string description,
        Quantity quantity,
        Guid? materialId = null,
        bool materialAutoSourcingEnabled = false)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainRuleViolation("procurement.purchase_request_item_description_required");

        if (string.IsNullOrWhiteSpace(quantity.Unit))
            throw new DomainRuleViolation("procurement.purchase_request_item_unit_required");

        if (quantity.Amount <= 0)
            throw new DomainRuleViolation("procurement.purchase_request_item_quantity_must_be_positive");

        if (materialId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_item_material_id_invalid");

        if (materialAutoSourcingEnabled && materialId is null)
            throw new DomainRuleViolation("procurement.purchase_request_item_auto_sourcing_requires_material");

        Id = Ids.New();
        Description = description.Trim();
        MaterialId = materialId;
        MaterialAutoSourcingEnabled = materialAutoSourcingEnabled;
        _quantityAmount = quantity.Amount;
        _quantityUnit = quantity.Unit.Trim();
        Status = PurchaseRequestLineStatus.Open;
        BudgetCheckResult = PurchaseRequestBudgetResult.NotChecked;
    }

    public Guid Id { get; private set; }

    public Guid PurchaseRequestId { get; private set; }

    public TenantId TenantId { get; set; }

    public string Description { get; private set; } = string.Empty;

    public Guid? MaterialId { get; private set; }

    public bool MaterialAutoSourcingEnabled { get; private set; }

    public PurchaseRequestRoute? Route { get; private set; }

    public PurchaseRequestLineStatus Status { get; private set; }

    public PurchaseRequestBudgetResult BudgetCheckResult { get; private set; }

    public string? BudgetReason { get; private set; }

    public Guid? DuplicateOfLineId { get; private set; }

    public string? DuplicateClearNote { get; private set; }

    public string? RouteChangeReason { get; private set; }

    public string? OverOrderReason { get; private set; }

    public string? OverDeliveryReason { get; private set; }

    public Quantity Quantity => new(_quantityAmount, _quantityUnit);

    public decimal QuantityAmount
    {
        get => _quantityAmount;
        private set => _quantityAmount = value;
    }

    public string QuantityUnit
    {
        get => _quantityUnit;
        private set => _quantityUnit = value;
    }

    public decimal OrderedQuantity
    {
        get => _orderedQuantity;
        private set => _orderedQuantity = value;
    }

    public decimal DeliveredQuantity
    {
        get => _deliveredQuantity;
        private set => _deliveredQuantity = value;
    }

    public decimal RemainingQuantity => Math.Max(0, _quantityAmount - _deliveredQuantity);

    public bool HasIssuedPurchaseOrder => _orderedQuantity > 0;

    public DateTime CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    internal void ValidateApproval(PurchaseRequestRoute route, string? budgetReason)
    {
        EnsureStatus(PurchaseRequestLineStatus.Open);
        ValidateRoute(route);

        if (BudgetCheckResult == PurchaseRequestBudgetResult.HardBlock)
            throw new DomainRuleViolation("procurement.purchase_request_budget_hard_block");

        if (BudgetCheckResult == PurchaseRequestBudgetResult.SoftOverrun && string.IsNullOrWhiteSpace(budgetReason))
        {
            throw new DomainRuleViolation("procurement.purchase_request_budget_reason_required");
        }

        if (!string.IsNullOrWhiteSpace(budgetReason) && budgetReason.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_budget_reason_too_long");
    }

    internal void ApplyApproval(PurchaseRequestRoute route, string? budgetReason)
    {
        ValidateApproval(route, budgetReason);

        Route = route;
        BudgetReason = string.IsNullOrWhiteSpace(budgetReason) ? null : budgetReason.Trim();
        if (route == PurchaseRequestRoute.AutoSourcing)
            Status = PurchaseRequestLineStatus.InSourcing;
    }

    public void RecordBudgetCheck(PurchaseRequestBudgetResult result)
    {
        if (Status != PurchaseRequestLineStatus.Open)
            throw new DomainRuleViolation("procurement.purchase_request_budget_check_not_allowed");
        if (!Enum.IsDefined(result))
            throw new DomainRuleViolation("procurement.purchase_request_budget_result_invalid");

        BudgetCheckResult = result;
        BudgetReason = null;
    }

    public void StartManualRfq()
    {
        EnsureStatus(PurchaseRequestLineStatus.Open);
        if (Route != PurchaseRequestRoute.ManualRfq)
            throw new DomainRuleViolation("procurement.purchase_request_line_route_mismatch");

        Status = PurchaseRequestLineStatus.InSourcing;
    }

    public void MarkAwaitingReview()
    {
        EnsureStatus(PurchaseRequestLineStatus.InSourcing);
        Status = PurchaseRequestLineStatus.AwaitingReview;
    }

    public void SwitchToManualRfq(string reason)
    {
        if (Status is not (PurchaseRequestLineStatus.InSourcing or PurchaseRequestLineStatus.AwaitingReview))
            throw new DomainRuleViolation("procurement.purchase_request_line_route_locked");

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.purchase_request_route_change_reason_required");
        if (reason.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_route_change_reason_too_long");

        if (HasIssuedPurchaseOrder)
            throw new DomainRuleViolation("procurement.purchase_request_line_route_locked");

        Route = PurchaseRequestRoute.ManualRfq;
        RouteChangeReason = reason.Trim();
        Status = PurchaseRequestLineStatus.Open;
    }

    public void StartPurchaseOrderDraft()
    {
        if (Status is not (PurchaseRequestLineStatus.Open or PurchaseRequestLineStatus.AwaitingReview))
            throw new DomainRuleViolation("procurement.purchase_request_line_invalid_transition");

        if (Route is null)
            throw new DomainRuleViolation("procurement.purchase_request_line_route_required");

        Status = PurchaseRequestLineStatus.PoDraft;
    }

    public void RecordPurchaseOrderIssued(decimal orderedQuantity, string? overOrderReason = null)
    {
        EnsureStatus(PurchaseRequestLineStatus.PoDraft);
        if (orderedQuantity <= 0)
            throw new DomainRuleViolation("procurement.purchase_request_order_quantity_must_be_positive");

        if (_orderedQuantity + orderedQuantity > _quantityAmount && string.IsNullOrWhiteSpace(overOrderReason))
            throw new DomainRuleViolation("procurement.purchase_request_over_order_reason_required");
        if (!string.IsNullOrWhiteSpace(overOrderReason) && overOrderReason.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_over_order_reason_too_long");

        _orderedQuantity += orderedQuantity;
        if (!string.IsNullOrWhiteSpace(overOrderReason))
            OverOrderReason = overOrderReason.Trim();
        Status = PurchaseRequestLineStatus.Ordered;
    }

    public void RecordAcceptedDelivery(decimal acceptedQuantity, string? overDeliveryReason = null)
    {
        if (Status is not (PurchaseRequestLineStatus.Ordered or PurchaseRequestLineStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_line_invalid_transition");

        if (acceptedQuantity <= 0)
            throw new DomainRuleViolation("procurement.purchase_request_delivery_quantity_must_be_positive");

        if (_deliveredQuantity + acceptedQuantity > _orderedQuantity && string.IsNullOrWhiteSpace(overDeliveryReason))
            throw new DomainRuleViolation("procurement.purchase_request_over_delivery_reason_required");
        if (!string.IsNullOrWhiteSpace(overDeliveryReason) && overDeliveryReason.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_over_delivery_reason_too_long");

        _deliveredQuantity += acceptedQuantity;
        if (!string.IsNullOrWhiteSpace(overDeliveryReason))
            OverDeliveryReason = overDeliveryReason.Trim();

        Status = _deliveredQuantity >= _quantityAmount
            ? PurchaseRequestLineStatus.Delivered
            : PurchaseRequestLineStatus.PartlyDelivered;
    }

    public void ShortClose(decimal underTolerancePct)
    {
        if (Status is not (PurchaseRequestLineStatus.Ordered or PurchaseRequestLineStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_line_invalid_transition");

        if (underTolerancePct is < 0 or > 100)
            throw new DomainRuleViolation("procurement.purchase_request_under_tolerance_invalid");

        var completionThreshold = _quantityAmount * (1 - underTolerancePct / 100m);
        if (_deliveredQuantity < completionThreshold)
            throw new DomainRuleViolation("procurement.purchase_request_short_close_below_tolerance");

        Status = PurchaseRequestLineStatus.Delivered;
    }

    public void Close()
    {
        EnsureStatus(PurchaseRequestLineStatus.Delivered);
        Status = PurchaseRequestLineStatus.Closed;
    }

    internal void MarkDuplicateOf(Guid duplicateLineId)
    {
        if (duplicateLineId == Guid.Empty || duplicateLineId == Id)
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_line_invalid");

        DuplicateOfLineId = duplicateLineId;
        DuplicateClearNote = null;
    }

    internal void ClearDuplicate(string note)
    {
        if (DuplicateOfLineId is null)
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_not_found");

        if (string.IsNullOrWhiteSpace(note))
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_clear_note_required");
        if (note.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_clear_note_too_long");

        DuplicateOfLineId = null;
        DuplicateClearNote = note.Trim();
    }

    internal void Cancel()
    {
        if (HasIssuedPurchaseOrder || Status is PurchaseRequestLineStatus.Delivered or PurchaseRequestLineStatus.Closed)
            throw new DomainRuleViolation("procurement.purchase_request_has_issued_po");

        if (Status == PurchaseRequestLineStatus.Cancelled)
            return;

        Status = PurchaseRequestLineStatus.Cancelled;
    }

    internal void AttachToRequest(Guid purchaseRequestId, TenantId tenantId)
    {
        if (purchaseRequestId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_id_required");

        if (!tenantId.IsValid)
            throw new DomainRuleViolation("procurement.purchase_request_tenant_required");

        if (PurchaseRequestId != Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_item_already_attached");

        PurchaseRequestId = purchaseRequestId;
        TenantId = tenantId;
    }

    private static void ValidateRoute(PurchaseRequestRoute route)
    {
        if (route == PurchaseRequestRoute.FrameworkCallOff)
            throw new DomainRuleViolation("procurement.purchase_request_framework_call_off_not_supported");

        if (!Enum.IsDefined(route))
            throw new DomainRuleViolation("procurement.purchase_request_line_route_invalid");
    }

    private void EnsureStatus(PurchaseRequestLineStatus expectedStatus)
    {
        if (Status != expectedStatus)
            throw new DomainRuleViolation("procurement.purchase_request_line_invalid_transition");
    }
}
