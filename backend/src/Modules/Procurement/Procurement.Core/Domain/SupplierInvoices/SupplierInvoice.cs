using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Contracts.Events;

namespace Construction.Procurement.Core.Domain.SupplierInvoices;

public enum SupplierInvoiceStatus
{
    Draft, Matched, RequiresReview, Disputed, PendingApproval, Approved, Posted, OnHold, Rejected, Cancelled, Reversed
}

public enum SupplierInvoiceType
{
    Invoice, CreditNote, DebitNote
}

public sealed class SupplierInvoice : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private SupplierInvoice() { }
    private readonly List<object> _pendingIntegrationEvents = [];

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string? InvoiceNumber { get; private set; }
    public string SupplierInvoiceNumber { get; private set; } = string.Empty;
    public string SupplierInvoiceNumberNormalized { get; private set; } = string.Empty;
    public Guid ProjectId { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid? PurchaseOrderVersionId { get; private set; }
    public SupplierInvoiceType DocumentType { get; private set; }
    public Guid? OriginalInvoiceId { get; private set; }
    public string? TaxCode { get; private set; }
    public DateOnly InvoiceDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal SubtotalAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal PrintedGrossAmount { get; private set; }
    public decimal DeductionAmount { get; private set; }
    public decimal WithholdingRatePct { get; private set; }
    public decimal WithholdingAmount { get; private set; }
    public decimal StampAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal AmountPaid { get; private set; }
    public SupplierInvoiceStatus Status { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? RegisteredAt { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? DisputeReason { get; private set; }
    public string? DisputeResolutionNote { get; private set; }
    public Guid? DisputeResolvedBy { get; private set; }
    public DateTimeOffset? DisputeResolvedAt { get; private set; }
    public string? DisputeFromStatus { get; private set; }
    public Guid? VarianceAcceptedBy { get; private set; }
    public DateTimeOffset? VarianceAcceptedAt { get; private set; }
    public string? VarianceAcceptanceNote { get; private set; }
    public string? HoldReason { get; private set; }
    public string? Comment { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }
    public List<SupplierInvoiceLine> Lines { get; private set; } = [];
    public IReadOnlyList<object> PendingIntegrationEvents => _pendingIntegrationEvents;

    public static SupplierInvoice CreateDraft(Guid id, TenantId tenantId, Guid projectId, Guid supplierId,
        Guid purchaseOrderId, Guid? purchaseOrderVersionId, string supplierInvoiceNumber,
        DateOnly invoiceDate, DateOnly dueDate, string currency, decimal deductionAmount,
        string? comment, Guid actorId, DateTimeOffset now, IEnumerable<SupplierInvoiceLineInput> lines,
        decimal? printedGrossAmount = null,
        SupplierInvoiceType documentType = SupplierInvoiceType.Invoice,
        Guid? originalInvoiceId = null,
        decimal withholdingRatePct = 0m,
        decimal stampAmount = 0m,
        string? taxCode = null)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || projectId == Guid.Empty || supplierId == Guid.Empty ||
            purchaseOrderId == Guid.Empty || actorId == Guid.Empty)
            throw Error("invoice_identity_invalid", "Invoice, tenant, project, supplier, PO and actor are required.");
        if (!Enum.IsDefined(documentType))
            throw Error("invoice_type_invalid", "The invoice document type is invalid.");
        if (documentType is SupplierInvoiceType.CreditNote or SupplierInvoiceType.DebitNote &&
            (originalInvoiceId is null || originalInvoiceId == Guid.Empty))
            throw Error("invoice_original_required", "A credit or debit note must reference its original invoice.");
        if (documentType == SupplierInvoiceType.Invoice && originalInvoiceId.HasValue)
            throw Error("invoice_original_unexpected", "Only a credit or debit note can reference an original invoice.");
        if (withholdingRatePct is < 0m or > 100m || stampAmount < 0m || taxCode is { Length: > 64 })
            throw Error("invoice_tax_values_invalid", "Withholding rate, stamp amount or tax code are invalid.");
        if (string.IsNullOrWhiteSpace(supplierInvoiceNumber) || supplierInvoiceNumber.Trim().Length > 128)
            throw Error("supplier_invoice_number_invalid", "The supplier invoice number is required and must be at most 128 characters.");
        if (invoiceDate == default || dueDate < invoiceDate || invoiceDate > DateOnly.FromDateTime(now.UtcDateTime))
            throw Error("invoice_dates_invalid", "Invoice date must not be in the future and due date cannot precede it.");
        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter) || deductionAmount < 0)
            throw Error("invoice_values_invalid", "Invoice currency and deduction amount are invalid.");

        var invoice = new SupplierInvoice
        {
            Id = id, TenantId = tenantId, ProjectId = projectId, SupplierId = supplierId,
            PurchaseOrderId = purchaseOrderId, PurchaseOrderVersionId = purchaseOrderVersionId,
            SupplierInvoiceNumber = supplierInvoiceNumber.Trim(),
            SupplierInvoiceNumberNormalized = supplierInvoiceNumber.Trim().Normalize().ToUpperInvariant(),
            InvoiceDate = invoiceDate, DueDate = dueDate, Currency = currency.ToUpperInvariant(),
            DocumentType = documentType, OriginalInvoiceId = originalInvoiceId, TaxCode = Clean(taxCode),
            DeductionAmount = deductionAmount, Comment = Clean(comment), Status = SupplierInvoiceStatus.Draft,
            RegisteredAt = now,
            CreatedAt = now.UtcDateTime, CreatedBy = actorId, UpdatedAt = now.UtcDateTime, UpdatedBy = actorId
        };
        foreach (var line in lines ?? throw Error("invoice_lines_required", "An invoice must have at least one line."))
            invoice.AddLine(line);
        if (invoice.Lines.Count == 0) throw Error("invoice_lines_required", "An invoice must have at least one line.");
        invoice.RecalculateAmounts(withholdingRatePct, stampAmount);
        invoice.ApplyTotals(deductionAmount, printedGrossAmount);
        return invoice;
    }

    public void Match(string? invoiceNumber, Guid? purchaseOrderVersionId,
        IReadOnlyDictionary<Guid, ThreeWayMatchResult> results, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Draft or SupplierInvoiceStatus.Disputed or SupplierInvoiceStatus.RequiresReview))
            throw Error("invoice_not_rematchable", "Only a new or disputed invoice can be matched again.");
        if (actorId == Guid.Empty || results.Count != Lines.Count)
            throw Error("invoice_match_invalid", "An actor and a match result for every invoice line are required.");
        var newlyRegistered = string.IsNullOrWhiteSpace(InvoiceNumber);
        if (newlyRegistered && string.IsNullOrWhiteSpace(invoiceNumber))
            throw Error("invoice_number_required", "A Platform invoice number is required before registration.");
        if (!newlyRegistered && !string.IsNullOrWhiteSpace(invoiceNumber) &&
            !string.Equals(InvoiceNumber, invoiceNumber.Trim(), StringComparison.Ordinal))
            throw Error("invoice_number_immutable", "A registered invoice number cannot be changed during rematching.");
        foreach (var line in Lines)
        {
            if (!results.TryGetValue(line.Id, out var match))
                throw Error("invoice_match_missing", "Every invoice line must be included in the match result.");
            line.RecordMatch(match);
        }
        if (newlyRegistered)
        {
            InvoiceNumber = invoiceNumber!.Trim();
            RegisteredAt ??= now;
        }
        PurchaseOrderVersionId = purchaseOrderVersionId;
        var hasExceptions = Lines.Any(line => line.MatchResult is InvoiceMatchLineResult.QtyOverReceived or
            InvoiceMatchLineResult.QtyOverOrdered or InvoiceMatchLineResult.NoReceipt or
            InvoiceMatchLineResult.ReceiptNotAccepted or InvoiceMatchLineResult.PriceVariance or
            InvoiceMatchLineResult.UnorderedItem);
        Status = hasExceptions ? SupplierInvoiceStatus.RequiresReview : SupplierInvoiceStatus.Matched;
        DisputeReason = null; Touch(actorId, now);
        if (newlyRegistered)
            _pendingIntegrationEvents.Add(new SupplierInvoiceRegisteredV1(Id, InvoiceNumber!,
                SupplierInvoiceNumber, ProjectId, SupplierId, PurchaseOrderId, TotalAmount, Currency,
                Snake(Status.ToString())));
        _pendingIntegrationEvents.Add(new SupplierInvoiceMatchedV1(Id, InvoiceNumber,
            SupplierInvoiceNumber, ProjectId, SupplierId, PurchaseOrderId, TotalAmount, Currency,
            Snake(Status.ToString()), Lines.OrderBy(line => line.LineNo).Select(line =>
                new SupplierInvoiceMatchedLineV1(line.PurchaseOrderLineId, line.Quantity,
                    line.MatchableQuantity, Snake(line.MatchResult.ToString()), line.AmountVariance,
                    line.AccruedAmountMatched)).ToArray()));
    }

    public void ReplaceForRematch(decimal deductionAmount, string? comment,
        IEnumerable<SupplierInvoiceLineInput> lines, Guid actorId, DateTimeOffset now,
        decimal? printedGrossAmount = null, decimal withholdingRatePct = 0m, decimal stampAmount = 0m,
        string? taxCode = null)
    {
        if (Status is not (SupplierInvoiceStatus.Draft or SupplierInvoiceStatus.RequiresReview))
            throw Error("invoice_not_editable", "Only a draft or invoice with match exceptions can be edited.");
        if (actorId == Guid.Empty || deductionAmount < 0m)
            throw Error("invoice_values_invalid", "A valid actor and non-negative deduction are required.");
        Lines.Clear();
        foreach (var line in lines ?? throw Error("invoice_lines_required", "An invoice needs at least one line."))
            AddLine(line);
        if (Lines.Count == 0)
            throw Error("invoice_lines_required", "An invoice needs at least one line.");
        if (withholdingRatePct is < 0m or > 100m || stampAmount < 0m || taxCode is { Length: > 64 })
            throw Error("invoice_tax_values_invalid", "Withholding rate, stamp amount or tax code are invalid.");
        RecalculateAmounts(withholdingRatePct, stampAmount);
        ApplyTotals(deductionAmount, printedGrossAmount);
        TaxCode = Clean(taxCode);
        Comment = Clean(comment);
        Status = SupplierInvoiceStatus.RequiresReview;
        DisputeReason = null;
        HoldReason = null;
        Touch(actorId, now);
    }

    public void Dispute(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Matched or SupplierInvoiceStatus.RequiresReview or SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted))
            throw Error("invoice_not_disputable", "Only a matched invoice can be disputed.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("invoice_dispute_reason_required", "A dispute reason and actor are required.");
        DisputeFromStatus = Status.ToString();
        Status = SupplierInvoiceStatus.Disputed; DisputeReason = reason.Trim(); Touch(actorId, now);
        _pendingIntegrationEvents.Add(new SupplierInvoiceDisputedV1(Id, InvoiceNumber, SupplierInvoiceNumber,
            ProjectId, SupplierId, PurchaseOrderId, TotalAmount, Currency, DisputeReason));
    }

    /// <summary>Accepts the three-way match variances with a review note and moves the invoice to Matched.</summary>
    public void AcceptVariance(string note, Guid actorId, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.RequiresReview)
            throw Error("invoice_variance_not_acceptable", "Only an invoice with match variances can accept its variance.");
        if (string.IsNullOrWhiteSpace(note) || actorId == Guid.Empty)
            throw Error("invoice_variance_note_required", "A variance acceptance note and actor are required.");
        foreach (var line in Lines)
            line.AcceptVariance();
        Status = SupplierInvoiceStatus.Matched;
        VarianceAcceptedBy = actorId;
        VarianceAcceptedAt = now;
        VarianceAcceptanceNote = note.Trim();
        DisputeReason = null;
        Touch(actorId, now);
        PublishMatchedEvent("matched");
    }

    /// <summary>Resolves a dispute with a resolution note and restores the invoice status.</summary>
    public void ResolveDispute(string resolution, Guid actorId, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.Disputed)
            throw Error("invoice_not_disputed", "Only a disputed invoice can resolve its dispute.");
        if (string.IsNullOrWhiteSpace(resolution) || actorId == Guid.Empty)
            throw Error("invoice_dispute_resolution_required", "A dispute resolution note and actor are required.");

        SupplierInvoiceStatus next;
        if (Enum.TryParse<SupplierInvoiceStatus>(DisputeFromStatus, ignoreCase: true, out var previous) &&
            previous is SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted)
            next = previous;
        else
            next = Lines.Any(line => IsMatchException(line.MatchResult))
                ? SupplierInvoiceStatus.RequiresReview
                : SupplierInvoiceStatus.Matched;

        DisputeResolutionNote = resolution.Trim();
        DisputeResolvedBy = actorId;
        DisputeResolvedAt = now;
        DisputeReason = null;
        DisputeFromStatus = null;
        Status = next;
        Touch(actorId, now);
        PublishMatchedEvent(Snake(next.ToString()));
    }

    public void PlaceOnHold(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Matched or SupplierInvoiceStatus.RequiresReview))
            throw Error("invoice_not_holdable", "Only a matched invoice or an invoice with a match exception can be put on hold.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("invoice_hold_reason_required", "A hold reason and actor are required.");
        Status = SupplierInvoiceStatus.OnHold;
        HoldReason = reason.Trim();
        Touch(actorId, now);
    }

    public void ReleaseHold(Guid actorId, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.OnHold || actorId == Guid.Empty)
            throw Error("invoice_not_on_hold", "The invoice is not on hold or the actor is invalid.");
        Status = Lines.Any(line => IsMatchException(line.MatchResult))
            ? SupplierInvoiceStatus.RequiresReview
            : SupplierInvoiceStatus.Matched;
        HoldReason = null;
        Touch(actorId, now);
    }

    public void Reject(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Draft or SupplierInvoiceStatus.RequiresReview or
            SupplierInvoiceStatus.OnHold or SupplierInvoiceStatus.Disputed))
            throw Error("invoice_not_rejectable", "Only an unapproved, review, held or disputed invoice can be rejected.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("invoice_rejection_reason_required", "A rejection reason and actor are required.");
        Status = SupplierInvoiceStatus.Rejected;
        DisputeReason = reason.Trim();
        HoldReason = null;
        Touch(actorId, now);
        PublishMatchReversalIfNeeded("rejected");
    }

    public void Cancel(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Draft or SupplierInvoiceStatus.Matched or
            SupplierInvoiceStatus.RequiresReview or SupplierInvoiceStatus.OnHold or SupplierInvoiceStatus.Disputed or
            SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted))
            throw Error("invoice_not_cancellable", "Only an invoice that has not been scheduled for payment can be cancelled.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("invoice_cancel_reason_required", "A cancellation reason and actor are required.");
        if (AmountPaid != 0m)
            throw Error("invoice_already_paid", "An invoice with a recorded payment cannot be cancelled.");
        Status = SupplierInvoiceStatus.Cancelled;
        DisputeReason = reason.Trim();
        HoldReason = null;
        ApprovalInstanceId = null;
        Touch(actorId, now);
        PublishMatchReversalIfNeeded("cancelled");
    }

    public void SubmitForApproval(Guid approvalInstanceId, Guid actorId, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.Matched)
            throw Error("invoice_match_required", "An invoice with unresolved match variances cannot be submitted for approval.");
        if (approvalInstanceId == Guid.Empty || actorId == Guid.Empty)
            throw Error("invoice_approval_invalid", "An approval instance and actor are required.");
        Status = SupplierInvoiceStatus.PendingApproval; ApprovalInstanceId = approvalInstanceId;
        SubmittedBy = actorId; SubmittedAt = now; Touch(actorId, now);
    }

    public void ApplyApprovalOutcome(Guid approvalInstanceId, bool approved, Guid actorId,
        string? reason, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.PendingApproval || ApprovalInstanceId != approvalInstanceId) return;
        if (actorId == Guid.Empty || actorId == SubmittedBy)
            throw Error("invoice_approver_separation_of_duties", "The submitter cannot approve their own invoice.");
        if (!approved && string.IsNullOrWhiteSpace(reason))
            throw Error("invoice_rejection_reason_required", "A rejection reason is required.");
        Status = approved ? SupplierInvoiceStatus.Approved : SupplierInvoiceStatus.Disputed;
        DisputeReason = approved ? null : reason!.Trim(); ApprovalInstanceId = null; Touch(actorId, now);
    }

    public void Post(Guid actorId, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.Approved)
            throw Error("invoice_not_approved", "Only an approved invoice can be posted.");
        if (actorId == Guid.Empty) throw Error("invoice_actor_invalid", "A posting actor is required.");
        Status = SupplierInvoiceStatus.Posted; PostedAt = now; Touch(actorId, now);
        _pendingIntegrationEvents.Add(new SupplierInvoicePostedV1(Id, InvoiceNumber!, ProjectId,
            SupplierId, PurchaseOrderId, TotalAmount, Currency, InvoiceDate, DueDate));
    }

    public IReadOnlyList<object> DrainIntegrationEvents()
    { var events = _pendingIntegrationEvents.ToArray(); _pendingIntegrationEvents.Clear(); return events; }

    public void RecordPayment(decimal amount, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted) ||
            amount <= 0 || actorId == Guid.Empty)
            throw Error("invoice_payment_invalid", "An approved invoice and positive payment amount are required.");
        if (AmountPaid + amount > TotalAmount)
            throw Error("invoice_payment_exceeds_balance", "Payment cannot exceed the invoice's unpaid balance.");
        AmountPaid = Round(AmountPaid + amount); Touch(actorId, now);
    }

    public void ReversePayment(decimal amount, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted) ||
            amount <= 0 || actorId == Guid.Empty || amount > AmountPaid)
            throw Error("invoice_payment_reversal_invalid", "A valid posted invoice payment can be reversed only once.");
        AmountPaid = Round(AmountPaid - amount); Touch(actorId, now);
    }

    private void AddLine(SupplierInvoiceLineInput input)
    {
        if (input.Quantity <= 0 || input.UnitPrice < 0 || input.TaxRatePct is < 0 or > 100 ||
            string.IsNullOrWhiteSpace(input.UnitCode) || input.UnitCode.Length > 32 ||
            input.ConversionFactor <= 0 || input.PurchaseOrderLineId == Guid.Empty || input.LineDescription is { Length: > 500 })
            throw Error("invoice_line_invalid", "Invoice line quantity, price, tax, unit and PO line are invalid.");
        if (Lines.Any(line => line.PurchaseOrderLineId == input.PurchaseOrderLineId))
            throw Error("invoice_duplicate_po_line", "An invoice can include a PO line only once.");
        Lines.Add(new SupplierInvoiceLine(Guid.CreateVersion7(), Id, TenantId, Lines.Count + 1, input));
    }

    private void RecalculateAmounts(decimal withholdingRatePct = 0m, decimal stampAmount = 0m)
    {
        SubtotalAmount = Round(Lines.Sum(line => line.Quantity * line.UnitPrice));
        TaxAmount = Round(Lines.Sum(line => line.Quantity * line.UnitPrice * line.TaxRatePct / 100m));
        WithholdingRatePct = withholdingRatePct;
        WithholdingAmount = Round(SubtotalAmount * withholdingRatePct / 100m);
        StampAmount = Round(stampAmount);
    }

    private void ApplyTotals(decimal deductionAmount, decimal? printedGrossAmount)
    {
        var gross = SubtotalAmount + TaxAmount + StampAmount;
        if (deductionAmount < 0m || deductionAmount + WithholdingAmount > gross)
            throw Error("invoice_deduction_invalid", "Deductions and withholding cannot exceed the invoice subtotal, tax and stamp.");
        if (printedGrossAmount.HasValue &&
            (printedGrossAmount.Value < 0m || Math.Abs(printedGrossAmount.Value - gross) > 1m))
            throw Error("invoice_printed_total_mismatch", "The printed invoice gross total must match the calculated amount within one currency unit.");
        PrintedGrossAmount = printedGrossAmount ?? gross;
        DeductionAmount = deductionAmount;
        TotalAmount = Round(gross - deductionAmount - WithholdingAmount);
        if (TotalAmount < 0m)
            throw Error("invoice_total_invalid", "The invoice net total cannot be negative.");
    }

    private void PublishMatchedEvent(string status)
    {
        if (string.IsNullOrWhiteSpace(InvoiceNumber))
            return;
        _pendingIntegrationEvents.Add(new SupplierInvoiceMatchedV1(Id, InvoiceNumber,
            SupplierInvoiceNumber, ProjectId, SupplierId, PurchaseOrderId, TotalAmount, Currency,
            status, Lines.OrderBy(line => line.LineNo).Select(line =>
                new SupplierInvoiceMatchedLineV1(line.PurchaseOrderLineId, line.Quantity,
                    line.MatchableQuantity, Snake(line.MatchResult.ToString()), line.AmountVariance,
                    line.AccruedAmountMatched)).ToArray()));
    }

    private void PublishMatchReversalIfNeeded(string terminalStatus)
    {
        if (string.IsNullOrWhiteSpace(InvoiceNumber)) return;
        _pendingIntegrationEvents.Add(new SupplierInvoiceMatchedV1(Id, InvoiceNumber,
            SupplierInvoiceNumber, ProjectId, SupplierId, PurchaseOrderId, TotalAmount, Currency,
            terminalStatus, Lines.OrderBy(line => line.LineNo).Select(line =>
                new SupplierInvoiceMatchedLineV1(line.PurchaseOrderLineId, line.Quantity,
                    line.MatchableQuantity, Snake(line.MatchResult.ToString()), line.AmountVariance,
                    line.AccruedAmountMatched)).ToArray(), Reversal: true));
    }

    private static bool IsMatchException(InvoiceMatchLineResult result) => result is
        InvoiceMatchLineResult.QtyOverReceived or InvoiceMatchLineResult.QtyOverOrdered or
        InvoiceMatchLineResult.NoReceipt or InvoiceMatchLineResult.ReceiptNotAccepted or
        InvoiceMatchLineResult.PriceVariance or InvoiceMatchLineResult.UnorderedItem;

    private void Touch(Guid actorId, DateTimeOffset now) { UpdatedBy = actorId; UpdatedAt = now.UtcDateTime; }
    private static DomainRuleViolation Error(string code, string message) => new($"procurement.{code}", message);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string Snake(string value) => string.Concat(value.Select((ch, index) => char.IsUpper(ch) && index > 0
        ? "_" + char.ToLowerInvariant(ch)
        : char.ToLowerInvariant(ch).ToString()));
    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}

public sealed class SupplierInvoiceLine : ITenantScopedEntity
{
    private SupplierInvoiceLine() { }
    internal SupplierInvoiceLine(Guid id, Guid invoiceId, TenantId tenantId, int lineNo, SupplierInvoiceLineInput input)
    {
        Id = id; SupplierInvoiceId = invoiceId; TenantId = tenantId; LineNo = lineNo;
        PurchaseOrderLineId = input.PurchaseOrderLineId; PurchaseOrderLineNo = input.PurchaseOrderLineNo;
        Description = input.LineDescription?.Trim() ?? string.Empty; Quantity = input.Quantity;
        UnitCode = input.UnitCode.Trim().ToUpperInvariant(); OriginalUnitCode = input.OriginalUnitCode?.Trim().ToUpperInvariant();
        ConversionFactor = input.ConversionFactor; UnitPrice = input.UnitPrice;
        TaxRatePct = input.TaxRatePct; LineAmount = Math.Round(input.Quantity * input.UnitPrice, 4, MidpointRounding.AwayFromZero);
        TaxAmount = Math.Round(LineAmount * input.TaxRatePct / 100m, 4, MidpointRounding.AwayFromZero);
        MatchResult = InvoiceMatchLineResult.UnorderedItem;
    }
    public Guid Id { get; private set; }
    public Guid SupplierInvoiceId { get; private set; }
    public TenantId TenantId { get; set; }
    public int LineNo { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public int PurchaseOrderLineNo { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public string? OriginalUnitCode { get; private set; }
    public decimal ConversionFactor { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRatePct { get; private set; }
    public decimal LineAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public InvoiceMatchLineResult MatchResult { get; private set; }
    public decimal MatchableQuantity { get; private set; }
    public decimal QuantityVariance { get; private set; }
    public decimal? PriceVariancePct { get; private set; }
    public decimal AmountVariance { get; private set; }
    public decimal AccruedAmountMatched { get; private set; }

    internal void RecordMatch(ThreeWayMatchResult match)
    {
        MatchResult = match.Result; MatchableQuantity = match.MatchableQty; QuantityVariance = match.QtyVariance;
        PriceVariancePct = match.PriceVariancePct; AmountVariance = match.AmountVariance;
        AccruedAmountMatched = match.AccruedAmountMatched;
    }

    internal void AcceptVariance()
    {
        if (MatchResult is not (InvoiceMatchLineResult.Matched or InvoiceMatchLineResult.WithinTolerance))
            MatchResult = InvoiceMatchLineResult.Matched;
    }
}

public sealed record SupplierInvoiceLineInput(Guid PurchaseOrderLineId, int PurchaseOrderLineNo,
    string? LineDescription, decimal Quantity, string UnitCode, decimal UnitPrice, decimal TaxRatePct,
    string? OriginalUnitCode = null, decimal ConversionFactor = 1m);
