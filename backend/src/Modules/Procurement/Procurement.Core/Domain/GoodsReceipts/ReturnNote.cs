using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Contracts.Events;

namespace Construction.Procurement.Core.Domain.GoodsReceipts;

public enum ReturnNoteStatus { Draft, Posted, Cancelled }

/// <summary>PRC-409: a supplier return against a posted goods receipt.</summary>
public sealed class ReturnNote : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private ReturnNote() { }
    private readonly List<object> _pendingIntegrationEvents = [];

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string? ReturnNumber { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public Guid SupplierId { get; private set; }
    public ReturnNoteStatus Status { get; private set; }
    public DateOnly ReturnDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string? Comment { get; private set; }
    public decimal TotalAmount { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public Guid? PostedBy { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }
    public List<ReturnNoteLine> Lines { get; private set; } = [];
    public IReadOnlyList<object> PendingIntegrationEvents => _pendingIntegrationEvents;

    public static ReturnNote CreateDraft(Guid id, TenantId tenantId, Guid projectId, Guid purchaseOrderId,
        Guid supplierId, Guid goodsReceiptId, DateOnly returnDate, string reason, string? comment,
        Guid actorId, DateTimeOffset now, IEnumerable<ReturnNoteLineInput> lines)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || projectId == Guid.Empty ||
            purchaseOrderId == Guid.Empty || supplierId == Guid.Empty || goodsReceiptId == Guid.Empty ||
            actorId == Guid.Empty)
            throw Error("return_note_identity_invalid", "Return note, tenant, project, PO, receipt, supplier and actor are required.");
        if (returnDate == default || returnDate > DateOnly.FromDateTime(now.UtcDateTime))
            throw Error("return_note_date_invalid", "The return date is required and cannot be in the future.");
        if (string.IsNullOrWhiteSpace(reason))
            throw Error("return_note_reason_required", "A return reason is required.");

        var note = new ReturnNote
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            PurchaseOrderId = purchaseOrderId,
            SupplierId = supplierId,
            GoodsReceiptId = goodsReceiptId,
            Status = ReturnNoteStatus.Draft,
            ReturnDate = returnDate,
            Reason = reason.Trim(),
            Comment = Clean(comment),
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };
        foreach (var line in lines ?? throw Error("return_note_lines_required", "A return note needs at least one line."))
            note.AddLine(line);
        if (note.Lines.Count == 0)
            throw Error("return_note_lines_required", "A return note needs at least one line.");
        note.RecalculateTotals();
        return note;
    }

    public void ReplaceDraft(DateOnly returnDate, string reason, string? comment, Guid actorId,
        DateTimeOffset now, IEnumerable<ReturnNoteLineInput> lines)
    {
        EnsureDraft();
        if (actorId == Guid.Empty || returnDate == default || returnDate > DateOnly.FromDateTime(now.UtcDateTime))
            throw Error("return_note_values_invalid", "Return date and actor are required and the date cannot be in the future.");
        if (string.IsNullOrWhiteSpace(reason))
            throw Error("return_note_reason_required", "A return reason is required.");
        var replacement = lines?.ToArray() ?? throw Error("return_note_lines_required", "A return note needs at least one line.");
        if (replacement.Length == 0)
            throw Error("return_note_lines_required", "A return note needs at least one line.");
        Lines.Clear();
        foreach (var line in replacement)
            AddLine(line);
        ReturnDate = returnDate;
        Reason = reason.Trim();
        Comment = Clean(comment);
        RecalculateTotals();
        Touch(actorId, now);
    }

        public void Post(string returnNumber, Guid actorId, DateTimeOffset now,
        IReadOnlyDictionary<Guid, decimal> acceptedByReceiptLine, IReadOnlyDictionary<Guid, decimal> alreadyReturnedByReceiptLine,
        string currency = "EGP")
    {
        EnsureDraft();
        if (actorId == Guid.Empty || string.IsNullOrWhiteSpace(returnNumber))
            throw Error("return_note_post_values_invalid", "A return number and actor are required to post.");
        foreach (var group in Lines.GroupBy(line => line.GoodsReceiptLineId))
        {
            if (!acceptedByReceiptLine.TryGetValue(group.Key, out var accepted))
                throw Error("return_note_receipt_line_invalid", "Every return line must reference a line on the posted goods receipt.");
            var requested = group.Sum(line => line.Quantity);
            var alreadyReturned = alreadyReturnedByReceiptLine.GetValueOrDefault(group.Key);
            if (alreadyReturned + requested > accepted + 0.00005m)
                throw Error("return_note_quantity_exceeds_accepted", "Returned quantity cannot exceed the accepted quantity left on the receipt line.");
        }
        ReturnNumber = returnNumber.Trim();
        Status = ReturnNoteStatus.Posted;
        PostedAt = now;
        PostedBy = actorId;
        _pendingIntegrationEvents.Add(new ReturnNotePostedV1(Id, ReturnNumber, GoodsReceiptId,
            PurchaseOrderId, ProjectId, SupplierId, ReturnDate, Reason, TotalAmount,
            string.IsNullOrWhiteSpace(currency) ? "EGP" : currency.Trim().ToUpperInvariant(), ToEventLines()));
        Touch(actorId, now);
    }

    public IReadOnlyList<object> DrainIntegrationEvents()
    {
        var events = _pendingIntegrationEvents.ToArray();
        _pendingIntegrationEvents.Clear();
        return events;
    }

    public void Cancel(string reason, Guid actorId, DateTimeOffset now, string currency = "EGP")
    {
        if (Status is not (ReturnNoteStatus.Draft or ReturnNoteStatus.Posted))
            throw Error("return_note_not_cancellable", "The return note is already cancelled.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("return_note_cancel_reason_required", "A cancellation reason and actor are required.");
        var wasPosted = Status == ReturnNoteStatus.Posted;
        Status = ReturnNoteStatus.Cancelled;
        CancelReason = reason.Trim();
        CancelledAt = now;
        CancelledBy = actorId;
        if (wasPosted && !string.IsNullOrWhiteSpace(ReturnNumber))
            _pendingIntegrationEvents.Add(new ReturnNoteCancelledV1(Id, ReturnNumber, GoodsReceiptId,
                PurchaseOrderId, ProjectId, SupplierId, CancelReason, TotalAmount,
                string.IsNullOrWhiteSpace(currency) ? "EGP" : currency.Trim().ToUpperInvariant(), ToEventLines()));
        Touch(actorId, now);
    }

    private ReturnNotePostedLineV1[] ToEventLines() => Lines.OrderBy(line => line.LineNo).Select(line =>
        new ReturnNotePostedLineV1(line.LineNo, line.GoodsReceiptLineId, line.PurchaseOrderLineId,
            line.Quantity, line.UnitPrice, line.LineAmount)).ToArray();

    private void AddLine(ReturnNoteLineInput input)
    {
        if (input.Quantity <= 0m || input.UnitPrice < 0m || input.GoodsReceiptLineId == Guid.Empty ||
            input.PurchaseOrderLineId == Guid.Empty || input.PurchaseOrderLineNo <= 0 ||
            string.IsNullOrWhiteSpace(input.UnitCode) || input.UnitCode.Length > 32 || input.Note is { Length: > 500 })
            throw Error("return_note_line_invalid", "Return line receipt line, PO line, quantity, unit and price are invalid.");
        Lines.Add(new ReturnNoteLine(Guid.CreateVersion7(), Id, TenantId, Lines.Count + 1, input));
    }

    private void RecalculateTotals() => TotalAmount = Math.Round(Lines.Sum(line => line.LineAmount), 4, MidpointRounding.AwayFromZero);
    private void EnsureDraft()
    {
        if (Status != ReturnNoteStatus.Draft)
            throw Error("return_note_not_draft", "Only a draft return note can be edited or posted.");
    }
    private void Touch(Guid actorId, DateTimeOffset now) { UpdatedBy = actorId; UpdatedAt = now.UtcDateTime; }
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DomainRuleViolation Error(string code, string message) => new($"procurement.{code}", message);
}

public sealed class ReturnNoteLine : ITenantScopedEntity
{
    private ReturnNoteLine() { }
    internal ReturnNoteLine(Guid id, Guid returnNoteId, TenantId tenantId, int lineNo, ReturnNoteLineInput input)
    {
        Id = id;
        ReturnNoteId = returnNoteId;
        TenantId = tenantId;
        LineNo = lineNo;
        GoodsReceiptLineId = input.GoodsReceiptLineId;
        PurchaseOrderLineId = input.PurchaseOrderLineId;
        PurchaseOrderLineNo = input.PurchaseOrderLineNo;
        Quantity = Math.Round(input.Quantity, 4, MidpointRounding.AwayFromZero);
        UnitCode = input.UnitCode.Trim().ToUpperInvariant();
        UnitPrice = Math.Round(input.UnitPrice, 4, MidpointRounding.AwayFromZero);
        LineAmount = Math.Round(Quantity * UnitPrice, 4, MidpointRounding.AwayFromZero);
        Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
    }

    public Guid Id { get; private set; }
    public Guid ReturnNoteId { get; private set; }
    public TenantId TenantId { get; set; }
    public int LineNo { get; private set; }
    public Guid GoodsReceiptLineId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public int PurchaseOrderLineNo { get; private set; }
    public decimal Quantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public decimal LineAmount { get; private set; }
    public string? Note { get; private set; }
}

public sealed record ReturnNoteLineInput(Guid GoodsReceiptLineId, Guid PurchaseOrderLineId,
    int PurchaseOrderLineNo, decimal Quantity, string UnitCode, decimal UnitPrice, string? Note = null);
