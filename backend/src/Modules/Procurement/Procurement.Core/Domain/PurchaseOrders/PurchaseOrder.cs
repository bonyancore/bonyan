using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Construction.Procurement.Contracts.Events;

namespace Construction.Procurement.Core.Domain.PurchaseOrders;

public sealed class PurchaseOrder : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private PurchaseOrder() { }
    private readonly List<object> _pendingIntegrationEvents = [];

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string PoNumber { get; private set; } = string.Empty;
    public Guid ProjectId { get; private set; }
    public Guid SupplierId { get; private set; }
    public PurchaseOrderOrigin Origin { get; private set; }
    public Guid? SourcePurchaseRequestId { get; private set; }
    public Guid? SourceRfqId { get; private set; }
    public Guid? SourceQuoteId { get; private set; }
    public PurchaseOrderStatus Status { get; private set; }
    public int CurrentVersionNo { get; private set; }
    public int? PendingVersionNo { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public DateTimeOffset? IssuedAt { get; private set; }
    public Guid? IssuedBy { get; private set; }
    public string? CancelReason { get; private set; }
    public string? ShortCloseReason { get; private set; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public List<PurchaseOrderVersion> Versions { get; private set; } = [];
    public PurchaseOrderVersion CurrentVersion => Versions.Single(version => version.VersionNo == CurrentVersionNo);
    public PurchaseOrderVersion? PendingVersion => PendingVersionNo is int number
        ? Versions.SingleOrDefault(version => version.VersionNo == number)
        : null;
    public IReadOnlyList<object> PendingIntegrationEvents => _pendingIntegrationEvents;

    public static PurchaseOrder Create(
        Guid id,
        TenantId tenantId,
        string poNumber,
        Guid projectId,
        Guid supplierId,
        PurchaseOrderOrigin origin,
        Guid? sourcePurchaseRequestId,
        Guid? sourceRfqId,
        Guid? sourceQuoteId,
        PurchaseOrderVersionInput version,
        Guid actorId,
        DateTimeOffset now)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || projectId == Guid.Empty || supplierId == Guid.Empty || actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_order_identity_invalid", "PO identity, tenant, project, supplier and actor are required.");
        if (string.IsNullOrWhiteSpace(poNumber))
            throw new DomainRuleViolation("procurement.purchase_order_number_required", "A PO number is required.");
        var invalidSource = !Enum.IsDefined(origin) || (origin switch
        {
            PurchaseOrderOrigin.Manual => sourcePurchaseRequestId.HasValue || sourceRfqId.HasValue || sourceQuoteId.HasValue,
            PurchaseOrderOrigin.PurchaseRequest => !sourcePurchaseRequestId.HasValue || sourcePurchaseRequestId == Guid.Empty ||
                sourceRfqId.HasValue || sourceQuoteId.HasValue,
            PurchaseOrderOrigin.RfqAward => !sourceRfqId.HasValue || sourceRfqId == Guid.Empty ||
                !sourceQuoteId.HasValue || sourceQuoteId == Guid.Empty || sourcePurchaseRequestId.HasValue,
            _ => true
        });
        if (invalidSource)
            throw new DomainRuleViolation("procurement.purchase_order_source_invalid", "Purchase order source references do not match the selected origin.");

        var order = new PurchaseOrder
        {
            Id = id,
            TenantId = tenantId,
            PoNumber = poNumber.Trim(),
            ProjectId = projectId,
            SupplierId = supplierId,
            Origin = origin,
            SourcePurchaseRequestId = sourcePurchaseRequestId,
            SourceRfqId = sourceRfqId,
            SourceQuoteId = sourceQuoteId,
            Status = PurchaseOrderStatus.Draft,
            CurrentVersionNo = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId
        };
        order.Versions.Add(PurchaseOrderVersion.Create(Guid.CreateVersion7(), id, tenantId, 1, version, now));
        return order;
    }

    public void ReplaceDraftVersion(PurchaseOrderVersionInput input, Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status != PurchaseOrderStatus.Draft || CurrentVersion.Status != PurchaseOrderVersionStatus.Draft)
            throw new DomainRuleViolation("procurement.po_version_frozen", "Only a draft PO version can be edited.");
        CurrentVersion.Replace(input);
        Touch(actorId, now);
    }

    public void SubmitForApproval(
        Guid approvalInstanceId,
        Guid actorId,
        ProcurementBudgetDecision budgetDecision,
        string? budgetReason,
        DateTimeOffset now)
    {
        var version = PendingVersion ?? CurrentVersion;
        if (version.Status != PurchaseOrderVersionStatus.Draft || Status is PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Closed)
            throw new DomainRuleViolation("procurement.po_not_editable", "The PO has no editable draft version.");
        if (approvalInstanceId == Guid.Empty || actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.approval_request_invalid", "An approval identity and submitter are required.");
        version.ValidateSchedule();
        if (budgetDecision == ProcurementBudgetDecision.HardBlock && string.IsNullOrWhiteSpace(budgetReason))
            throw new DomainRuleViolation("procurement.po_over_budget", "A hard budget block requires an authorized override reason.");

        version.MarkPendingApproval(budgetDecision, budgetReason);
        ApprovalInstanceId = approvalInstanceId;
        SubmittedBy = actorId;
        Status = PurchaseOrderStatus.PendingApproval;
        Touch(actorId, now);
    }

    public void ApplyApprovalOutcome(Guid approvalInstanceId, bool approved, Guid actorId, string? comment, DateTimeOffset now)
    {
        if (Status != PurchaseOrderStatus.PendingApproval || ApprovalInstanceId != approvalInstanceId)
            return;
        if (actorId == Guid.Empty || actorId == SubmittedBy)
            throw new DomainRuleViolation("procurement.approver_separation_of_duties", "The submitter cannot approve their own PO.");

        var version = PendingVersion ?? CurrentVersion;
        var previousVersion = PendingVersionNo.HasValue ? CurrentVersion : null;
        if (!approved)
        {
            if (string.IsNullOrWhiteSpace(comment))
                throw new DomainRuleViolation("procurement.approval_rejection_reason_required", "A rejection reason is required.");
            version.MarkRejected(comment);
            if (PendingVersionNo is int rejectedVersion)
            {
                PendingVersionNo = null;
                Status = PurchaseOrderStatus.Issued;
                version.MarkSuperseded();
            }
            else
            {
                Status = PurchaseOrderStatus.Draft;
            }
            ClearApproval();
            Touch(actorId, now);
            return;
        }

        version.MarkApproved(actorId, now);
        ApprovedBy = actorId;
        ApprovedAt = now;
        if (PendingVersionNo is int approvedVersion)
        {
            var previous = CurrentVersion;
            previous.MarkSuperseded();
            CurrentVersionNo = approvedVersion;
            PendingVersionNo = null;
            Status = PurchaseOrderStatus.Issued;
            version.MarkAmendmentApproved(ApprovedBy.Value, now);
            _pendingIntegrationEvents.Add(CreateChangedEvent(previousVersion!, version));
        }
        else
        {
            Status = PurchaseOrderStatus.Approved;
        }
        ClearApproval();
        Touch(actorId, now);
    }

    public void Issue(Guid actorId, bool supplierEligible, bool periodOpen, DateTimeOffset now)
    {
        if (Status != PurchaseOrderStatus.Approved || CurrentVersion.Status != PurchaseOrderVersionStatus.Approved)
            throw new DomainRuleViolation("procurement.po_not_approved", "Only an approved PO can be issued.");
        if (!supplierEligible)
            throw new DomainRuleViolation(
                "procurement.supplier_not_eligible",
                "Only an approved, non-blocked supplier can receive a purchase order.");
        if (!periodOpen)
            throw new DomainRuleViolation("procurement.period_closed", "The purchase order date is in a closed period.");
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_order_actor_invalid", "An issuing actor is required.");

        Status = PurchaseOrderStatus.Issued;
        CurrentVersion.MarkIssued();
        IssuedAt = now;
        IssuedBy = actorId;
        _pendingIntegrationEvents.Add(CreateIssuedEvent(now));
        Touch(actorId, now);
    }

    public void CreateAmendment(string changeReason, Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status != PurchaseOrderStatus.Issued || CurrentVersion.Status != PurchaseOrderVersionStatus.Issued)
            throw new DomainRuleViolation("procurement.po_not_amendable", "Only an issued PO can be amended.");
        if (PendingVersionNo.HasValue)
            throw new DomainRuleViolation("procurement.amendment_exists", "Only one PO amendment may be open at a time.");
        if (string.IsNullOrWhiteSpace(changeReason))
            throw new DomainRuleViolation("procurement.po_change_reason_required", "A reason is required for an amendment.");

        var nextVersion = CurrentVersion.CloneAsDraft(Guid.CreateVersion7(), CurrentVersionNo + 1, changeReason.Trim(), now);
        Versions.Add(nextVersion);
        PendingVersionNo = nextVersion.VersionNo;
        Touch(actorId, now);
    }

    public void ReplaceAmendment(PurchaseOrderVersionInput input, Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        var version = PendingVersion ?? throw new DomainRuleViolation("procurement.po_not_amendable", "There is no open amendment to edit.");
        if (version.Status != PurchaseOrderVersionStatus.Draft)
            throw new DomainRuleViolation("procurement.po_version_frozen", "Only a draft amendment can be edited.");
        version.Replace(input);
        Touch(actorId, now);
    }

    /// <summary>Records the supplier's confirmation of an issued purchase order.</summary>
    public void Acknowledge(Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status != PurchaseOrderStatus.Issued)
            throw new DomainRuleViolation("procurement.po_not_acknowledgeable", "Only an issued purchase order can be acknowledged.");

        Status = PurchaseOrderStatus.Acknowledged;
        AcknowledgedAt = now;
        Touch(actorId, now);
    }

    /// <summary>Short-closes an issued/acknowledged/received purchase order with a reason.</summary>
    public void ShortClose(string reason, Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status is not (PurchaseOrderStatus.Issued or PurchaseOrderStatus.Acknowledged or
            PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received or PurchaseOrderStatus.Invoiced))
            throw new DomainRuleViolation("procurement.po_not_closable", "Only an issued, acknowledged, received or invoiced purchase order can be short-closed.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.po_short_close_reason_required", "A reason is required to short-close a purchase order.");

        Status = PurchaseOrderStatus.Closed;
        ShortCloseReason = reason.Trim();
        Touch(actorId, now);
    }

    /// <summary>Updates the fulfilment status from posted goods receipts (PRC-407).</summary>
    public void RecordReceiptProgress(bool allLinesFullyReceived, bool anyAccepted, Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status is PurchaseOrderStatus.Closed or PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Draft or
            PurchaseOrderStatus.PendingApproval or PurchaseOrderStatus.Approved or PurchaseOrderStatus.Invoiced or
            PurchaseOrderStatus.Paid)
            return;

        var next = !anyAccepted
            ? (AcknowledgedAt.HasValue ? PurchaseOrderStatus.Acknowledged : PurchaseOrderStatus.Issued)
            : (allLinesFullyReceived ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartlyReceived);
        if (Status == next)
            return;
        Status = next;
        Touch(actorId, now);
    }

    /// <summary>True when every payable invoice of the order is fully settled.</summary>
    public static bool AreAllInvoicesSettled(IEnumerable<(decimal TotalAmount, decimal AmountPaid)> invoices)
    {
        var list = invoices.ToArray();
        return list.Length > 0 && list.All(invoice =>
            invoice.TotalAmount > 0m && invoice.AmountPaid >= invoice.TotalAmount - 0.00005m);
    }

    /// <summary>Moves the order to Paid only when all payable invoices are settled, otherwise reverts Paid.</summary>
    public void ApplyInvoiceSettlement(bool allPayableInvoicesSettled, Guid actorId, DateTimeOffset now)
    {
        if (allPayableInvoicesSettled)
            MarkPaid(actorId, now);
        else
            RevokePayment(actorId, now);
    }

    /// <summary>Moves an issued or received order to Invoiced when an invoice is posted (PRC-407).</summary>
    public void MarkInvoiced(Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status is not (PurchaseOrderStatus.Issued or PurchaseOrderStatus.Acknowledged or
            PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received))
            return;
        Status = PurchaseOrderStatus.Invoiced;
        Touch(actorId, now);
    }

    /// <summary>Moves an invoiced order to Paid when its invoices are fully settled (PRC-407).</summary>
    public void MarkPaid(Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status != PurchaseOrderStatus.Invoiced)
            return;
        Status = PurchaseOrderStatus.Paid;
        Touch(actorId, now);
    }

    /// <summary>Reverts Paid to Invoiced when a payment execution is reversed (PRC-407).</summary>
    public void RevokePayment(Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status != PurchaseOrderStatus.Paid)
            return;
        Status = PurchaseOrderStatus.Invoiced;
        Touch(actorId, now);
    }

    public void Cancel(string reason, bool hasReceipts, bool hasInvoices, Guid actorId, DateTimeOffset now)
    {
        EnsureActor(actorId);
        if (Status is PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Closed)
            throw new DomainRuleViolation("procurement.po_not_cancellable", "The PO is already closed or cancelled.");
        if (hasReceipts)
            throw new DomainRuleViolation("procurement.po_has_receipts", "A PO with receipts cannot be cancelled.");
        if (hasInvoices)
            throw new DomainRuleViolation("procurement.po_has_invoices", "A PO with invoices cannot be cancelled.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.po_cancel_reason_required", "A cancellation reason is required.");

        var shouldPublishCancellation = Status == PurchaseOrderStatus.Issued;
        Status = PurchaseOrderStatus.Cancelled;
        CancelReason = reason.Trim();
        PendingVersion?.MarkCancelled();
        PendingVersionNo = null;
        ClearApproval();
        if (shouldPublishCancellation)
            _pendingIntegrationEvents.Add(CreateCancelledEvent());
        Touch(actorId, now);
    }

    public IReadOnlyList<object> DrainIntegrationEvents()
    {
        var events = _pendingIntegrationEvents.ToArray();
        _pendingIntegrationEvents.Clear();
        return events;
    }

    private PurchaseOrderIssuedV1 CreateIssuedEvent(DateTimeOffset issuedAt)
    {
        var version = CurrentVersion;
        return new PurchaseOrderIssuedV1(
            Id,
            PoNumber,
            version.VersionNo,
            ProjectId,
            SupplierId,
            issuedAt,
            version.OrderDate,
            version.PaymentTermsCode,
            version.CreditDays,
            version.TotalAmount,
            version.BaseTotalAmount,
            version.Currency,
            version.FxRate,
            version.Lines.Select(line => new PurchaseOrderIssuedLineV1(
                line.LineNo,
                line.PurchaseRequestLineId,
                line.MaterialId,
                line.WorkPackageId,
                line.CostCodeId,
                line.Quantity,
                line.UnitCode,
                line.UnitPrice,
                line.DiscountPct,
                line.LineAmount,
                version.GetBaseLandedAmount(line),
                version.GetLandedUnitPrice(line),
                line.LeadTimeDays,
                line.NeededByDate)).ToArray());
    }

    private PurchaseOrderChangedV1 CreateChangedEvent(PurchaseOrderVersion previous, PurchaseOrderVersion current)
    {
        var previousLines = previous.Lines.ToDictionary(line => line.LineNo);
        return new PurchaseOrderChangedV1(
            Id,
            current.VersionNo,
            previous.VersionNo,
            "amendment",
            current.ChangeReason ?? throw new InvalidOperationException("An approved amendment needs its change reason."),
            Round(current.BaseTotalAmount - previous.BaseTotalAmount),
            current.Lines.Select(line => new PurchaseOrderChangedLineV1(
                line.LineNo,
                line.PurchaseRequestLineId,
                line.MaterialId,
                line.WorkPackageId,
                line.CostCodeId,
                line.Quantity,
                line.UnitCode,
                line.UnitPrice,
                line.DiscountPct,
                line.LineAmount,
                current.GetBaseLandedAmount(line),
                Round(current.GetBaseLandedAmount(line) -
                    (previousLines.TryGetValue(line.LineNo, out var oldLine) ? previous.GetBaseLandedAmount(oldLine) : 0m)),
                current.GetLandedUnitPrice(line),
                line.LeadTimeDays,
                line.NeededByDate)).ToArray());
    }

    private PurchaseOrderCancelledV1 CreateCancelledEvent()
    {
        var version = CurrentVersion;
        return new PurchaseOrderCancelledV1(
            Id,
            version.VersionNo,
            CancelReason ?? throw new InvalidOperationException("A cancelled PO needs a reason."),
            version.BaseTotalAmount,
            version.Lines.Select(line => new PurchaseOrderCancelledLineV1(
                line.LineNo, line.WorkPackageId, line.CostCodeId,
                version.GetBaseLandedAmount(line))).ToArray());
    }

    private void ClearApproval()
    {
        ApprovalInstanceId = null;
        SubmittedBy = null;
    }

    private static void EnsureActor(Guid actorId)
    {
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.purchase_order_actor_invalid", "A valid purchase order actor is required.");
    }

    private void Touch(Guid actorId, DateTimeOffset now)
    {
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    private static decimal Round(decimal amount) => Math.Round(amount, 4, MidpointRounding.AwayFromZero);
}

public sealed record PurchaseOrderVersionInput(
    DateOnly OrderDate,
    string Currency,
    decimal FxRate,
    decimal HeaderDiscountAmount,
    decimal TransportAmount,
    decimal TransportVatRatePct,
    IReadOnlyList<PurchaseOrderLineInput> Lines,
    string? PaymentTermsCode = null,
    int CreditDays = 0,
    decimal OtherChargesAmount = 0m);

public sealed record PurchaseOrderLineInput(
    Guid? PurchaseRequestLineId,
    Guid? QuoteLineId,
    Guid? MaterialId,
    string Description,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal VatRatePct,
    Guid WorkPackageId,
    Guid CostCodeId,
    DateOnly NeededByDate,
    IReadOnlyList<PurchaseOrderDeliverySlotInput> Schedule,
    bool ReceiptRequired = true,
    int LeadTimeDays = 0);

public sealed record PurchaseOrderDeliverySlotInput(DateOnly PlannedDate, decimal PlannedQuantity);

public sealed record ProcurementBudgetSnapshot(
    ProcurementBudgetMode Mode,
    decimal? BudgetAmount,
    decimal? ExposureAmount,
    decimal ProposedAmount,
    decimal? RemainingAmount,
    decimal? OverrunAmount,
    string Currency,
    string? Reason)
{
    public static ProcurementBudgetSnapshot Evaluate(
        ProcurementBudgetMode mode,
        decimal? budgetAmount,
        decimal? exposureAmount,
        decimal proposedAmount,
        string currency,
        string? reason = null)
    {
        if (proposedAmount < 0 || budgetAmount < 0 || exposureAmount < 0 ||
            currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter))
            throw new DomainRuleViolation("procurement.budget_input_invalid", "Budget values and currency are invalid.");
        if (mode == ProcurementBudgetMode.Off)
            return new ProcurementBudgetSnapshot(mode, null, null, proposedAmount, null, null, currency.ToUpperInvariant(), Normalize(reason));
        if (!budgetAmount.HasValue || !exposureAmount.HasValue)
            throw new DomainRuleViolation("procurement.budget_snapshot_missing", "An active budget check requires an approved budget and current exposure.");

        var remaining = budgetAmount.Value - exposureAmount.Value - proposedAmount;
        var overrun = Math.Max(-remaining, 0m);
        return new ProcurementBudgetSnapshot(
            mode,
            budgetAmount,
            exposureAmount,
            proposedAmount,
            remaining,
            overrun,
            currency.ToUpperInvariant(),
            Normalize(reason));
    }

    public ProcurementBudgetDecision Decision => Mode switch
    {
        ProcurementBudgetMode.Off => ProcurementBudgetDecision.NotChecked,
        ProcurementBudgetMode.Warn when OverrunAmount > 0 => ProcurementBudgetDecision.Warning,
        ProcurementBudgetMode.Block when OverrunAmount > 0 => ProcurementBudgetDecision.HardBlock,
        _ => ProcurementBudgetDecision.WithinBudget
    };

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
