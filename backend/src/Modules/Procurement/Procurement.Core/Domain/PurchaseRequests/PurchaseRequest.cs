using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.PurchaseRequests;

public sealed class PurchaseRequest : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private readonly List<PurchaseRequestItem> _items = [];

    private PurchaseRequest() { }

    private PurchaseRequest(
        Guid id,
        Guid projectId,
        Guid requestedBy,
        TenantId tenantId,
        DateTimeOffset createdAt,
        PurchaseRequestOrigin origin)
    {
        Id = id;
        ProjectId = projectId;
        RequestedBy = requestedBy;
        TenantId = tenantId;
        CreatedAt = createdAt.UtcDateTime;
        UpdatedAt = CreatedAt;
        Origin = origin;
        Status = PurchaseRequestStatus.Draft;
    }

    public Guid Id { get; private set; }

    public Guid ProjectId { get; private set; }

    public Guid RequestedBy { get; private set; }

    public TenantId TenantId { get; set; }

    public string? RequestNumber { get; private set; }

    public string? ApprovalReference { get; private set; }

    public string? RejectionReason { get; private set; }

    public string? CancellationReason { get; private set; }

    public Guid? WorkPackageId { get; private set; }

    public string? WorkPackageCode { get; private set; }

    public string? WorkPackageName { get; private set; }

    public Guid? SourceEventId { get; private set; }

    public PurchaseRequestOrigin Origin { get; private set; }

    public PurchaseRequestStatus Status { get; private set; }

    public bool DuplicateFlag { get; private set; }

    public DateTime? SubmittedAt { get; private set; }

    public DateTime? ApprovedAt { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public DateTime CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public uint RowVersion { get; set; }

    public IReadOnlyList<PurchaseRequestItem> Items => _items.AsReadOnly();

    public static PurchaseRequest Create(
        Guid id,
        Guid projectId,
        Guid requestedBy,
        TenantId tenantId,
        DateTimeOffset createdAt,
        PurchaseRequestOrigin origin = PurchaseRequestOrigin.Manual)
    {
        if (id == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_id_required");

        if (projectId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_project_required");

        if (requestedBy == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_requester_required");

        if (!tenantId.IsValid)
            throw new DomainRuleViolation("procurement.purchase_request_tenant_required");

        if (createdAt == default)
            throw new DomainRuleViolation("procurement.purchase_request_created_at_required");

        if (!Enum.IsDefined(origin))
            throw new DomainRuleViolation("procurement.purchase_request_origin_invalid");

        return new PurchaseRequest(id, projectId, requestedBy, tenantId, createdAt, origin);
    }

    public void AddItem(PurchaseRequestItem item)
    {
        if (item is null)
            throw new DomainRuleViolation("procurement.purchase_request_item_required");

        EnsureStatus(PurchaseRequestStatus.Draft);
        item.AttachToRequest(Id, TenantId);
        _items.Add(item);
    }

    public void AssignRequestNumber(string requestNumber)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);

        if (string.IsNullOrWhiteSpace(requestNumber) || requestNumber.Trim().Length > 80)
            throw new DomainRuleViolation("procurement.purchase_request_number_required");

        if (RequestNumber is not null)
            throw new DomainRuleViolation("procurement.purchase_request_number_already_assigned");

        RequestNumber = requestNumber.Trim();
    }

    public void AttachWorkPackageSnapshot(Guid workPackageId, string code, string name)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);

        if (workPackageId == Guid.Empty)
            throw new DomainRuleViolation("procurement.work_package_id_required");

        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 80 ||
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
            throw new DomainRuleViolation("procurement.work_package_snapshot_required");

        WorkPackageId = workPackageId;
        WorkPackageCode = code.Trim();
        WorkPackageName = name.Trim();
    }

    public void SetSourceEvent(Guid eventId)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);
        if (eventId == Guid.Empty)
            throw new DomainRuleViolation("procurement.source_event_id_required");
        if (SourceEventId is not null)
            throw new DomainRuleViolation("procurement.source_event_already_assigned");
        SourceEventId = eventId;
        Origin = PurchaseRequestOrigin.SiteRequest;
    }

    public void Submit(DateTimeOffset? submittedAt = null)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);

        if (_items.Count == 0)
            throw new DomainRuleViolation("procurement.purchase_request_items_required");

        var submitted = submittedAt ?? DateTimeOffset.UtcNow;
        if (submitted == default)
            throw new DomainRuleViolation("procurement.purchase_request_submitted_at_required");

        SubmittedAt = submitted.UtcDateTime;
        Status = PurchaseRequestStatus.Submitted;
    }

    public void Approve(string? approvalReference = null) => ApproveWithRouting(approvalReference);

    public void ApproveWithRouting(
        string? approvalReference = null,
        IReadOnlyDictionary<Guid, PurchaseRequestRoute>? routeOverrides = null,
        IReadOnlyDictionary<Guid, string>? budgetReasons = null,
        Guid? approvedBy = null,
        DateTimeOffset? approvedAt = null)
    {
        EnsureStatus(PurchaseRequestStatus.Submitted);

        if (routeOverrides is not null && routeOverrides.Keys.Any(id => _items.All(item => item.Id != id)))
            throw new DomainRuleViolation("procurement.purchase_request_line_not_found");

        if (budgetReasons is not null && budgetReasons.Keys.Any(id => _items.All(item => item.Id != id)))
            throw new DomainRuleViolation("procurement.purchase_request_line_not_found");

        var approvalTime = approvedAt ?? DateTimeOffset.UtcNow;
        if (approvalTime == default)
            throw new DomainRuleViolation("procurement.purchase_request_approved_at_required");
        if (!string.IsNullOrWhiteSpace(approvalReference) && approvalReference.Trim().Length > 200)
            throw new DomainRuleViolation("procurement.purchase_request_approval_reference_too_long");
        if (approvedBy == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_approver_invalid");

        var resolvedRoutes = new Dictionary<Guid, PurchaseRequestRoute>(_items.Count);
        var resolvedReasons = new Dictionary<Guid, string?>(_items.Count);
        foreach (var item in _items)
        {
            var route = routeOverrides is not null && routeOverrides.TryGetValue(item.Id, out var overrideRoute)
                ? overrideRoute
                : item.MaterialAutoSourcingEnabled
                    ? PurchaseRequestRoute.AutoSourcing
                    : PurchaseRequestRoute.ManualRfq;

            var reason = budgetReasons is not null && budgetReasons.TryGetValue(item.Id, out var overrideReason)
                ? overrideReason
                : null;

            item.ValidateApproval(route, reason);
            resolvedRoutes.Add(item.Id, route);
            resolvedReasons.Add(item.Id, reason);
        }

        foreach (var item in _items)
            item.ApplyApproval(resolvedRoutes[item.Id], resolvedReasons[item.Id]);

        ApprovalReference = string.IsNullOrWhiteSpace(approvalReference) ? null : approvalReference.Trim();
        ApprovedBy = approvedBy;
        ApprovedAt = approvalTime.UtcDateTime;
        Status = PurchaseRequestStatus.Approved;
        RefreshDerivedStatus();
    }

    public void Reject(string? reason = null)
    {
        EnsureStatus(PurchaseRequestStatus.Submitted);
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.purchase_request_reject_reason_required");
        if (reason.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_reject_reason_too_long");

        RejectionReason = reason.Trim();
        Status = PurchaseRequestStatus.Rejected;
    }

    public void Cancel(string? reason = null)
    {
        if (Status is not (PurchaseRequestStatus.Draft or PurchaseRequestStatus.Submitted or PurchaseRequestStatus.Approved))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");

        if (_items.Any(item => item.HasIssuedPurchaseOrder))
            throw new DomainRuleViolation("procurement.purchase_request_has_issued_po");

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.purchase_request_cancel_reason_required");
        if (reason.Trim().Length > 1000)
            throw new DomainRuleViolation("procurement.purchase_request_cancel_reason_too_long");

        foreach (var item in _items)
            item.Cancel();

        CancellationReason = reason.Trim();
        Status = PurchaseRequestStatus.Cancelled;
    }

    public void MarkDuplicateOf(Guid lineId, Guid duplicateOfLineId)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);
        if (_items.All(item => item.Id != duplicateOfLineId))
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_line_not_found");
        GetLine(lineId).MarkDuplicateOf(duplicateOfLineId);
        DuplicateFlag = true;
    }

    public void ClearDuplicate(Guid lineId, string note)
    {
        if (Status is not (PurchaseRequestStatus.Submitted or PurchaseRequestStatus.Approved))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");

        GetLine(lineId).ClearDuplicate(note);
        DuplicateFlag = _items.Any(item => item.DuplicateOfLineId is not null);
    }

    public void StartManualRfq(Guid lineId)
    {
        EnsureCanRouteApprovedLine();
        GetLine(lineId).StartManualRfq();
        RefreshDerivedStatus();
    }

    public void MarkLineAwaitingReview(Guid lineId)
    {
        EnsureCanRouteApprovedLine();
        GetLine(lineId).MarkAwaitingReview();
        RefreshDerivedStatus();
    }

    public void SwitchLineToManualRfq(Guid lineId, string reason)
    {
        EnsureCanRouteApprovedLine();
        GetLine(lineId).SwitchToManualRfq(reason);
        RefreshDerivedStatus();
    }

    public void StartPurchaseOrderDraft(Guid lineId)
    {
        EnsureCanRouteApprovedLine();
        GetLine(lineId).StartPurchaseOrderDraft();
        RefreshDerivedStatus();
    }

    public void RecordPurchaseOrderIssued(Guid lineId, decimal orderedQuantity, string? overOrderReason = null)
    {
        EnsureCanRouteApprovedLine();
        GetLine(lineId).RecordPurchaseOrderIssued(orderedQuantity, overOrderReason);
        RefreshDerivedStatus();
    }

    public void RecordAcceptedDelivery(Guid lineId, decimal acceptedQuantity, string? overDeliveryReason = null)
    {
        if (Status is not (PurchaseRequestStatus.Ordered or PurchaseRequestStatus.PartlyOrdered or PurchaseRequestStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");

        GetLine(lineId).RecordAcceptedDelivery(acceptedQuantity, overDeliveryReason);
        RefreshDerivedStatus();
    }

    public void ShortCloseLine(Guid lineId, decimal underTolerancePct)
    {
        if (Status is not (PurchaseRequestStatus.Ordered or PurchaseRequestStatus.PartlyOrdered or PurchaseRequestStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");

        GetLine(lineId).ShortClose(underTolerancePct);
        RefreshDerivedStatus();
    }

    public void CloseLine(Guid lineId)
    {
        if (Status is not (PurchaseRequestStatus.Delivered or PurchaseRequestStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");

        GetLine(lineId).Close();
        RefreshDerivedStatus();
    }

    private PurchaseRequestItem GetLine(Guid lineId) =>
        _items.SingleOrDefault(item => item.Id == lineId)
        ?? throw new DomainRuleViolation("procurement.purchase_request_line_not_found");

    private void EnsureCanRouteApprovedLine()
    {
        if (Status is not (PurchaseRequestStatus.Approved or PurchaseRequestStatus.PartlyOrdered or PurchaseRequestStatus.PartlyDelivered))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");
    }

    private void RefreshDerivedStatus()
    {
        if (Status is not (PurchaseRequestStatus.Approved or PurchaseRequestStatus.PartlyOrdered or
            PurchaseRequestStatus.Ordered or PurchaseRequestStatus.PartlyDelivered or PurchaseRequestStatus.Delivered or
            PurchaseRequestStatus.Closed))
        {
            return;
        }

        var activeItems = _items.Where(item => item.Status != PurchaseRequestLineStatus.Cancelled).ToArray();
        if (activeItems.Length == 0 || _items.All(item => item.Status is PurchaseRequestLineStatus.Closed or PurchaseRequestLineStatus.Cancelled))
        {
            Status = PurchaseRequestStatus.Closed;
            return;
        }

        if (activeItems.All(item => item.Status is PurchaseRequestLineStatus.Delivered or PurchaseRequestLineStatus.Closed))
        {
            Status = PurchaseRequestStatus.Delivered;
            return;
        }

        if (activeItems.Any(item => item.Status == PurchaseRequestLineStatus.PartlyDelivered ||
            item.Status == PurchaseRequestLineStatus.Delivered || item.Status == PurchaseRequestLineStatus.Closed))
        {
            Status = PurchaseRequestStatus.PartlyDelivered;
            return;
        }

        var hasIssuedOrder = activeItems.Any(item => item.Status == PurchaseRequestLineStatus.Ordered);
        if (hasIssuedOrder)
        {
            Status = activeItems.All(item => item.Status == PurchaseRequestLineStatus.Ordered)
                ? PurchaseRequestStatus.Ordered
                : PurchaseRequestStatus.PartlyOrdered;
            return;
        }

        Status = PurchaseRequestStatus.Approved;
    }

    private void EnsureStatus(PurchaseRequestStatus expectedStatus)
    {
        if (Status != expectedStatus)
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");
    }
}
