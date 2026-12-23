using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.PurchaseRequests;

/// <summary>
/// Purchase request aggregate. It owns request transitions and coordinates item changes
/// so one invalid item cannot leave an approval or cancellation half-applied.
/// </summary>
public sealed class PurchaseRequest : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private readonly List<PurchaseRequestItem> _items = [];

    private PurchaseRequest() { } // For EF Core.

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string Origin { get; private set; } = "manual";
    public Guid? SiteRequestId { get; private set; }
    public string? PrNumber { get; private set; }
    public Guid? RequestedBy { get; private set; }
    public Guid? ConfirmedBy { get; private set; }
    public string? Currency { get; private set; }
    public string? Priority { get; private set; }
    public string? Notes { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public decimal? EstimatedAmount => _items.Any(item => !item.EstimatedAmount.HasValue)
        ? null
        : _items.Sum(item => item.EstimatedAmount.GetValueOrDefault());
    public PurchaseRequestStatus Status { get; private set; }
    public bool IsDuplicate { get; private set; }
    public IReadOnlyCollection<PurchaseRequestItem> Items => _items.AsReadOnly();
    public BudgetReviewResult? BudgetResult { get; private set; }
    public string? ApprovalReason { get; private set; }
    public string? RejectionReason { get; private set; }
    public string? CancellationReason { get; private set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public static PurchaseRequest Create(Guid id, TenantId tenantId, Guid projectId)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Purchase request id cannot be empty.", nameof(id));

        tenantId.EnsureValid();
        if (projectId == Guid.Empty)
            throw new ArgumentException("Project id cannot be empty.", nameof(projectId));

        return new PurchaseRequest
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            Origin = "manual",
            Status = PurchaseRequestStatus.Draft
        };
    }

    public void AddItem(PurchaseRequestItem item)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);
        ArgumentNullException.ThrowIfNull(item);
        if (_items.Any(existing => existing.Id == item.Id))
            throw new DomainRuleViolation("procurement.purchase_request_duplicate_item_id");

        item.AttachToRequest(Id, TenantId);

        _items.Add(item);
    }

    public void UpdateDraftContent(string currency, string? priority, string? notes)
    {
        EnsureStatus(PurchaseRequestStatus.Draft);
        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter))
            throw new DomainRuleViolation("procurement.purchase_request_currency_invalid");

        var normalizedPriority = (priority?.Trim().ToLowerInvariant() ?? "normal");
        if (normalizedPriority is not ("normal" or "urgent"))
            throw new DomainRuleViolation("procurement.purchase_request_priority_invalid");

        Currency = currency.ToUpperInvariant();
        Priority = normalizedPriority;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public void ClearItems()
    {
        EnsureStatus(PurchaseRequestStatus.Draft);
        _items.Clear();
    }

    public static PurchaseRequest CreateManual(Guid id, TenantId tenantId, Guid projectId,
        string prNumber, Guid requestedBy, string currency, string? priority = null, string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(prNumber) || requestedBy == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_identity_invalid");
        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter))
            throw new DomainRuleViolation("procurement.purchase_request_currency_invalid");

        var normalizedPriority = priority?.Trim().ToLowerInvariant() ?? "normal";
        if (normalizedPriority is not ("normal" or "urgent"))
            throw new DomainRuleViolation("procurement.purchase_request_priority_invalid");

        var request = Create(id, tenantId, projectId);
        request.PrNumber = prNumber;
        request.RequestedBy = requestedBy;
        request.Currency = currency.ToUpperInvariant();
        request.Priority = normalizedPriority;
        request.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return request;
    }

    public static PurchaseRequest CreateFromSiteRequest(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        string prNumber,
        Guid siteRequestId,
        Guid requestedBy,
        Guid confirmedBy,
        string currency,
        string? priority,
        string? notes,
        BudgetReviewResult budgetResult)
    {
        if (siteRequestId == Guid.Empty || confirmedBy == Guid.Empty || !Enum.IsDefined(budgetResult))
            throw new DomainRuleViolation("procurement.purchase_request_identity_invalid");

        var request = CreateManual(id, tenantId, projectId, prNumber, requestedBy, currency, priority, notes);
        request.Origin = "site_request";
        request.SiteRequestId = siteRequestId;
        request.ConfirmedBy = confirmedBy;
        request.BudgetResult = budgetResult;
        return request;
    }

    public void SubmitForApproval(Guid approvalInstanceId, Guid submittedBy)
    {
        if (approvalInstanceId == Guid.Empty || submittedBy == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_request_identity_invalid");
        if (_items.Count == 0)
            throw new DomainRuleViolation("procurement.purchase_request_no_items");
        if (Currency is null || PrNumber is null ||
            EstimatedAmount is not (> 0m and <= PurchaseRequestItem.MaximumAmount))
            throw new DomainRuleViolation("procurement.purchase_request_estimate_invalid");
        if (BudgetResult == BudgetReviewResult.HardBlock)
            throw new DomainRuleViolation("procurement.purchase_request_budget_hard_block");

        foreach (var item in _items)
            item.EnsureCanStartSourcing();

        Submit();
        ApprovalInstanceId = approvalInstanceId;
        SubmittedBy = submittedBy;
        // PR estimates can be reviewed before a Cost budget is available.
        BudgetResult ??= BudgetReviewResult.NotChecked;
    }

    public void Submit()
    {
        EnsureStatus(PurchaseRequestStatus.Draft);
        if (_items.Count == 0)
            throw new DomainRuleViolation("procurement.purchase_request_no_items");

        if (_items.Any(item => item.Status != PurchaseRequestItemStatus.Open))
            throw new DomainRuleViolation("procurement.purchase_request_item_invalid_transition");

        Status = PurchaseRequestStatus.Submitted;
    }

    public void Approve(BudgetReviewResult budgetReviewResult, string? reason = null)
    {
        EnsureStatus(PurchaseRequestStatus.Submitted);
        if (!Enum.IsDefined(budgetReviewResult))
            throw new DomainRuleViolation("procurement.budget_review_result_invalid");

        if (budgetReviewResult == BudgetReviewResult.HardBlock)
            throw new DomainRuleViolation("procurement.purchase_request_budget_hard_block");

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (budgetReviewResult == BudgetReviewResult.SoftOverrun && normalizedReason is null)
            throw new DomainRuleViolation("procurement.purchase_request_budget_reason_required");

        // Validate every item first. Applying starts only after the full aggregate passes.
        foreach (var item in _items)
            item.EnsureCanStartSourcing();

        foreach (var item in _items)
            item.StartSourcing();

        BudgetResult = budgetReviewResult;
        ApprovalReason = normalizedReason;
        Status = PurchaseRequestStatus.Approved;
    }

    public void Reject(string reason)
    {
        EnsureStatus(PurchaseRequestStatus.Submitted);
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.purchase_request_rejection_reason_required");

        RejectionReason = reason.Trim();
        Status = PurchaseRequestStatus.Rejected;
    }

    public void Cancel(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.purchase_request_cancellation_reason_required");

        if (_items.Any(item => item.OrderedQuantity.Amount > 0m))
            throw new DomainRuleViolation("procurement.purchase_request_has_purchase_order");

        EnsureOneOfStatuses(PurchaseRequestStatus.Draft, PurchaseRequestStatus.Submitted, PurchaseRequestStatus.Approved);

        // Validate every item before changing any of them.
        foreach (var item in _items)
            item.EnsureCanCancel();

        foreach (var item in _items)
            item.Cancel();

        CancellationReason = reason.Trim();
        Status = PurchaseRequestStatus.Cancelled;
    }

    public void MarkItemAwaitingReview(Guid itemId)
    {
        EnsureItemWorkflowIsOpen();
        FindItem(itemId).MarkAwaitingReview();
        RecalculateStatus();
    }

    public void CreateItemPurchaseOrderDraft(Guid itemId)
    {
        EnsureItemWorkflowIsOpen();
        FindItem(itemId).CreatePurchaseOrderDraft();
        RecalculateStatus();
    }

    public void RecordItemOrder(Guid itemId, Quantity quantity)
    {
        EnsureItemWorkflowIsOpen();
        FindItem(itemId).RecordOrder(quantity);
        RecalculateStatus();
    }

    public void RecordItemReceipt(Guid itemId, Quantity quantity)
    {
        EnsureItemWorkflowIsOpen();
        FindItem(itemId).RecordReceipt(quantity);
        RecalculateStatus();
    }

    public void CloseItem(Guid itemId)
    {
        EnsureItemWorkflowIsOpen();
        FindItem(itemId).Close();
        RecalculateStatus();
    }

    public void FlagItemAsDuplicate(Guid itemId, Guid duplicateOfItemId)
    {
        EnsureOneOfStatuses(
            PurchaseRequestStatus.Draft,
            PurchaseRequestStatus.Submitted,
            PurchaseRequestStatus.Approved,
            PurchaseRequestStatus.PartlyOrdered,
            PurchaseRequestStatus.Ordered,
            PurchaseRequestStatus.PartlyDelivered,
            PurchaseRequestStatus.Delivered);
        FindItem(itemId).FlagDuplicate(duplicateOfItemId);
        IsDuplicate = true;
    }

    public void ClearItemDuplicateFlag(Guid itemId, string reviewNote)
    {
        EnsureItemWorkflowIsOpen();
        FindItem(itemId).ClearDuplicate(reviewNote);
    }

    private void RecalculateStatus()
    {
        if (_items.All(item => item.Status == PurchaseRequestItemStatus.Closed))
        {
            Status = PurchaseRequestStatus.Closed;
            return;
        }

        if (_items.All(item => item.ReceivedQuantity.Amount >= item.RequestedQuantity.Amount))
        {
            Status = PurchaseRequestStatus.Delivered;
            return;
        }

        if (_items.Any(item => item.ReceivedQuantity.Amount > 0m))
        {
            Status = PurchaseRequestStatus.PartlyDelivered;
            return;
        }

        if (_items.All(item => item.OrderedQuantity.Amount >= item.RequestedQuantity.Amount))
        {
            Status = PurchaseRequestStatus.Ordered;
            return;
        }

        Status = _items.Any(item => item.OrderedQuantity.Amount > 0m)
            ? PurchaseRequestStatus.PartlyOrdered
            : PurchaseRequestStatus.Approved;
    }

    private PurchaseRequestItem FindItem(Guid itemId) =>
        _items.FirstOrDefault(item => item.Id == itemId)
        ?? throw new DomainRuleViolation("procurement.purchase_request_item_not_found");

    private void EnsureItemWorkflowIsOpen()
    {
        EnsureOneOfStatuses(
            PurchaseRequestStatus.Approved,
            PurchaseRequestStatus.PartlyOrdered,
            PurchaseRequestStatus.Ordered,
            PurchaseRequestStatus.PartlyDelivered,
            PurchaseRequestStatus.Delivered);
    }

    private void EnsureStatus(PurchaseRequestStatus expected)
    {
        if (Status != expected)
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");
    }

    private void EnsureOneOfStatuses(params PurchaseRequestStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw new DomainRuleViolation("procurement.purchase_request_invalid_transition");
    }
}
