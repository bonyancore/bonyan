using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Contracts.Events;

namespace Construction.Procurement.Core.Domain.SupplierInvoices;

public enum SupplierInvoiceStatus
{
    Draft, Matched, RequiresReview, Disputed, PendingApproval, Approved, Posted, Cancelled, Reversed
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
    public DateOnly InvoiceDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal SubtotalAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal DeductionAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal AmountPaid { get; private set; }
    public SupplierInvoiceStatus Status { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? DisputeReason { get; private set; }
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
        string? comment, Guid actorId, DateTimeOffset now, IEnumerable<SupplierInvoiceLineInput> lines)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || projectId == Guid.Empty || supplierId == Guid.Empty ||
            purchaseOrderId == Guid.Empty || actorId == Guid.Empty)
            throw Error("invoice_identity_invalid", "Invoice, tenant, project, supplier, PO and actor are required.");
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
            DeductionAmount = deductionAmount, Comment = Clean(comment), Status = SupplierInvoiceStatus.Draft,
            CreatedAt = now.UtcDateTime, CreatedBy = actorId, UpdatedAt = now.UtcDateTime, UpdatedBy = actorId
        };
        foreach (var line in lines ?? throw Error("invoice_lines_required", "An invoice must have at least one line."))
            invoice.AddLine(line);
        if (invoice.Lines.Count == 0) throw Error("invoice_lines_required", "An invoice must have at least one line.");
        invoice.RecalculateAmounts();
        if (deductionAmount > invoice.SubtotalAmount + invoice.TaxAmount)
            throw Error("invoice_deduction_invalid", "Deductions cannot exceed the invoice subtotal and tax.");
        invoice.TotalAmount = Round(invoice.SubtotalAmount + invoice.TaxAmount - deductionAmount);
        return invoice;
    }

    public void Match(string? invoiceNumber, Guid? purchaseOrderVersionId,
        IReadOnlyDictionary<Guid, ThreeWayMatchResult> results, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Draft or SupplierInvoiceStatus.Disputed or SupplierInvoiceStatus.RequiresReview))
            throw Error("invoice_not_rematchable", "Only a new or disputed invoice can be matched again.");
        if (actorId == Guid.Empty || results.Count != Lines.Count)
            throw Error("invoice_match_invalid", "An actor and a match result for every invoice line are required.");
        foreach (var line in Lines)
        {
            if (!results.TryGetValue(line.Id, out var match))
                throw Error("invoice_match_missing", "Every invoice line must be included in the match result.");
            line.RecordMatch(match);
        }
        var newlyRegistered = string.IsNullOrWhiteSpace(InvoiceNumber) && !string.IsNullOrWhiteSpace(invoiceNumber);
        if (!string.IsNullOrWhiteSpace(invoiceNumber)) InvoiceNumber = invoiceNumber.Trim();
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

    public void Dispute(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (SupplierInvoiceStatus.Matched or SupplierInvoiceStatus.RequiresReview))
            throw Error("invoice_not_disputable", "Only a matched invoice can be disputed.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("invoice_dispute_reason_required", "A dispute reason and actor are required.");
        Status = SupplierInvoiceStatus.Disputed; DisputeReason = reason.Trim(); Touch(actorId, now);
        _pendingIntegrationEvents.Add(new SupplierInvoiceDisputedV1(Id, InvoiceNumber, SupplierInvoiceNumber,
            ProjectId, SupplierId, PurchaseOrderId, TotalAmount, Currency, DisputeReason));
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
        if (Status != SupplierInvoiceStatus.Posted || amount <= 0 || actorId == Guid.Empty)
            throw Error("invoice_payment_invalid", "A posted invoice and positive payment amount are required.");
        if (AmountPaid + amount > TotalAmount)
            throw Error("invoice_payment_exceeds_balance", "Payment cannot exceed the invoice's unpaid balance.");
        AmountPaid = Round(AmountPaid + amount); Touch(actorId, now);
    }

    public void ReversePayment(decimal amount, Guid actorId, DateTimeOffset now)
    {
        if (Status != SupplierInvoiceStatus.Posted || amount <= 0 || actorId == Guid.Empty || amount > AmountPaid)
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

    private void RecalculateAmounts()
    {
        SubtotalAmount = Round(Lines.Sum(line => line.Quantity * line.UnitPrice));
        TaxAmount = Round(Lines.Sum(line => line.Quantity * line.UnitPrice * line.TaxRatePct / 100m));
    }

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
}

public sealed record SupplierInvoiceLineInput(Guid PurchaseOrderLineId, int PurchaseOrderLineNo,
    string? LineDescription, decimal Quantity, string UnitCode, decimal UnitPrice, decimal TaxRatePct,
    string? OriginalUnitCode = null, decimal ConversionFactor = 1m);
