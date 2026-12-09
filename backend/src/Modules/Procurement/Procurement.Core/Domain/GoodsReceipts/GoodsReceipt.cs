using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Contracts.Events;

namespace Construction.Procurement.Core.Domain.GoodsReceipts;

public enum GoodsReceiptStatus { Draft, Posted, Cancelled, Reversed }
public enum GoodsReceiptToleranceDecision { Within, OverAcceptedWithPermission, UnderNoted }

public static class GoodsReceiptAttachmentKind
{
    public const string DeliveredGoods = "delivered_goods";
    public const string DeliveryNote = "delivery_note";
    public const string RejectedGoods = "rejected_goods";
    public const string Other = "other";
}

public sealed class GoodsReceipt : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private GoodsReceipt() { }
    private readonly List<object> _pendingIntegrationEvents = [];
    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string? GrnNumber { get; private set; }
    public Guid ClientRef { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid PurchaseOrderVersionId { get; private set; }
    public Guid SupplierId { get; private set; }
    public GoodsReceiptStatus Status { get; private set; }
    public DateOnly ReceiptDate { get; private set; }
    public string? DeliveryNoteNo { get; private set; }
    public string? VehicleRef { get; private set; }
    public Guid ReceivedBy { get; private set; }
    public Guid? SiteZoneId { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public Guid? PostedBy { get; private set; }
    public DateTimeOffset? ReversedAt { get; private set; }
    public Guid? ReversedBy { get; private set; }
    public string? ReversalReason { get; private set; }
    public string? OverToleranceReason { get; private set; }
    public DateTimeOffset? DeviceCapturedAt { get; private set; }
    public string? Comment { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }
    public List<GoodsReceiptLine> Lines { get; private set; } = [];
    public List<GoodsReceiptAttachment> Attachments { get; private set; } = [];
    public IReadOnlyList<object> PendingIntegrationEvents => _pendingIntegrationEvents;

    public static GoodsReceipt CreateDraft(Guid id, TenantId tenantId, Guid clientRef, Guid projectId,
        Guid purchaseOrderId, Guid purchaseOrderVersionId, Guid supplierId, DateOnly receiptDate, string? deliveryNoteNo,
        string? vehicleRef, Guid receivedBy, Guid? siteZoneId, DateTimeOffset? deviceCapturedAt,
        string? comment, Guid actorId, DateTimeOffset now, IEnumerable<GoodsReceiptLineInput> lines,
        IEnumerable<GoodsReceiptAttachmentInput>? attachments = null)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || clientRef == Guid.Empty || projectId == Guid.Empty ||
            purchaseOrderId == Guid.Empty || purchaseOrderVersionId == Guid.Empty || supplierId == Guid.Empty || receivedBy == Guid.Empty || actorId == Guid.Empty)
            throw Error("receipt_identity_invalid", "Receipt, tenant, client reference, project, PO, supplier, receiver and actor are required.");
        if (receiptDate == default || receiptDate > DateOnly.FromDateTime(now.UtcDateTime))
            throw Error("receipt_date_invalid", "The receipt date is required and cannot be in the future.");

        var receipt = new GoodsReceipt
        {
            Id = id, TenantId = tenantId, ClientRef = clientRef, ProjectId = projectId,
            PurchaseOrderId = purchaseOrderId, PurchaseOrderVersionId = purchaseOrderVersionId,
            SupplierId = supplierId, Status = GoodsReceiptStatus.Draft,
            ReceiptDate = receiptDate, DeliveryNoteNo = Normalize(deliveryNoteNo),
            VehicleRef = Normalize(vehicleRef), ReceivedBy = receivedBy, SiteZoneId = siteZoneId,
            DeviceCapturedAt = deviceCapturedAt, Comment = Normalize(comment),
            CreatedAt = now.UtcDateTime, CreatedBy = actorId, UpdatedAt = now.UtcDateTime, UpdatedBy = actorId
        };
        foreach (var line in lines ?? throw Error("receipt_lines_required", "A receipt needs at least one line."))
            receipt.AddLine(line);
        foreach (var attachment in attachments ?? []) receipt.AddAttachment(attachment);
        if (receipt.Lines.Count == 0) throw Error("receipt_lines_required", "A receipt needs at least one line.");
        return receipt;
    }

    public void ReplaceDraft(DateOnly receiptDate, string? deliveryNoteNo, string? vehicleRef,
        Guid receivedBy, string? comment, Guid actorId, DateTimeOffset now,
        IEnumerable<GoodsReceiptLineInput> lines, IEnumerable<GoodsReceiptAttachmentInput>? attachments = null)
    {
        EnsureDraft();
        if (actorId == Guid.Empty || receivedBy == Guid.Empty || receiptDate == default ||
            receiptDate > DateOnly.FromDateTime(now.UtcDateTime))
            throw Error("receipt_values_invalid", "Receipt date, receiver and actor are invalid.");
        var replacement = lines?.ToArray() ?? throw Error("receipt_lines_required", "A receipt needs at least one line.");
        if (replacement.Length == 0) throw Error("receipt_lines_required", "A receipt needs at least one line.");
        Lines.Clear(); Attachments.Clear();
        foreach (var line in replacement) AddLine(line);
        foreach (var attachment in attachments ?? []) AddAttachment(attachment);
        ReceiptDate = receiptDate; DeliveryNoteNo = Normalize(deliveryNoteNo);
        VehicleRef = Normalize(vehicleRef); ReceivedBy = receivedBy; Comment = Normalize(comment);
        Touch(actorId, now);
    }

    public void Post(string grnNumber, Guid actorId, DateTimeOffset now, bool periodOpen,
        bool requireReceiptEvidence, bool mayAcceptOver, string? acceptOverReason,
        IReadOnlyDictionary<Guid, GoodsReceiptPoLineSnapshot> poLines,
        IReadOnlyDictionary<Guid, decimal> acceptedQuantityToDate)
    {
        EnsureDraft();
        if (actorId == Guid.Empty || string.IsNullOrWhiteSpace(grnNumber))
            throw Error("receipt_post_values_invalid", "A GRN number and posting actor are required.");
        if (!periodOpen) throw Error("period_closed", "The accounting period is closed.");
        if (Lines.All(line => line.DeliveredQty <= 0))
            throw Error("receipt_lines_required", "At least one receipt line must have a positive delivered quantity.");
        if (requireReceiptEvidence && !Attachments.Any(a => a.Kind is GoodsReceiptAttachmentKind.DeliveryNote or GoodsReceiptAttachmentKind.DeliveredGoods))
            throw Error("receipt_evidence_required", "Attach a delivery note or a photo of the delivered goods.");

        var acceptedOverLimit = false;
        foreach (var line in Lines)
        {
            if (!poLines.TryGetValue(line.PurchaseOrderLineId, out var poLine))
                throw Error("po_line_not_found", "A receipt line does not belong to the current PO version.");
            if (!string.Equals(line.UnitCode, poLine.UnitCode, StringComparison.OrdinalIgnoreCase))
                throw Error("receipt_unit_mismatch", "The receipt quantity must use the PO line unit.");
            if (line.RejectedQty > 0 && string.IsNullOrWhiteSpace(line.RejectionReason))
                throw Error("receipt_rejection_reason_required", "A rejection reason is required when any quantity is rejected.");
            if (line.RejectedQty > 0 && !Attachments.Any(a => a.Kind == GoodsReceiptAttachmentKind.RejectedGoods && a.GoodsReceiptLineId == line.Id))
                throw Error("receipt_rejection_evidence_required", "A photo of rejected goods is required for every rejected line.");

            var newTotal = acceptedQuantityToDate.GetValueOrDefault(line.PurchaseOrderLineId) + line.AcceptedQty;
            var overLimit = poLine.OrderedQty * (1m + poLine.OverTolerancePct / 100m);
            if (newTotal > overLimit)
            {
                if (!mayAcceptOver || string.IsNullOrWhiteSpace(acceptOverReason))
                    throw Error("receipt_exceeds_tolerance", "The accepted quantity exceeds the PO delivery tolerance.");
                acceptedOverLimit = true;
                line.MarkOverAccepted(poLine.UnitPrice, poLine.DiscountPct);
            }
            else line.MarkPosted(poLine.UnitPrice, poLine.DiscountPct);
        }
        if (acceptedOverLimit && string.IsNullOrWhiteSpace(acceptOverReason))
            throw Error("receipt_over_reason_required", "A reason is required to accept an over-delivery.");
        OverToleranceReason = acceptedOverLimit ? acceptOverReason!.Trim() : null;
        GrnNumber = grnNumber.Trim(); Status = GoodsReceiptStatus.Posted;
        PostedAt = now; PostedBy = actorId; Touch(actorId, now);
        _pendingIntegrationEvents.Add(new GoodsReceiptPostedV1(Id, GrnNumber, PurchaseOrderId,
            ProjectId, SupplierId, ReceiptDate, Lines.Sum(line => line.AcceptedAmount ?? 0m),
            Lines.Select(line => new GoodsReceiptPostedLineV1(line.LineNo, line.PurchaseOrderLineId,
                line.DeliveredQty, line.AcceptedQty, line.RejectedQty, line.UnitCode,
                line.AcceptedUnitPrice ?? 0m, line.AcceptedAmount ?? 0m)).ToArray()));
    }

    public void Discard(Guid actorId, DateTimeOffset now)
    {
        EnsureDraft();
        if (actorId == Guid.Empty || actorId != CreatedBy)
            throw Error("receipt_discard_not_authorized", "Only the draft creator can discard this receipt.");
        Status = GoodsReceiptStatus.Cancelled; Touch(actorId, now);
    }

    public void Reverse(string reason, Guid actorId, DateTimeOffset now, bool periodOpen,
        IReadOnlyDictionary<Guid, decimal> acceptedQuantityToDate,
        IReadOnlyDictionary<Guid, decimal> invoicedQuantityByPoLine)
    {
        if (Status != GoodsReceiptStatus.Posted) throw Error("receipt_not_posted", "Only a posted receipt can be reversed.");
        if (string.IsNullOrWhiteSpace(reason) || actorId == Guid.Empty)
            throw Error("receipt_reversal_reason_required", "A reversal reason and actor are required.");
        if (!periodOpen) throw Error("period_closed", "The accounting period is closed.");
        foreach (var line in Lines)
            if (acceptedQuantityToDate.GetValueOrDefault(line.PurchaseOrderLineId) - line.AcceptedQty <
                invoicedQuantityByPoLine.GetValueOrDefault(line.PurchaseOrderLineId))
                throw Error("receipt_already_invoiced", "The accepted quantity has already been invoiced.");
        Status = GoodsReceiptStatus.Reversed; ReversedAt = now; ReversedBy = actorId;
        ReversalReason = reason.Trim(); Touch(actorId, now);
        _pendingIntegrationEvents.Add(new GoodsReceiptReversedV1(Id, GrnNumber!, PurchaseOrderId,
            ProjectId, SupplierId, ReversalReason, Lines.Select(line => new GoodsReceiptReversedLineV1(
                line.PurchaseOrderLineId, line.AcceptedQty, line.AcceptedAmount ?? 0m)).ToArray()));
    }

    public IReadOnlyList<object> DrainIntegrationEvents()
    { var events = _pendingIntegrationEvents.ToArray(); _pendingIntegrationEvents.Clear(); return events; }

    private void AddLine(GoodsReceiptLineInput input)
    {
        if (input.PurchaseOrderLineId == Guid.Empty || input.PurchaseOrderLineNo <= 0 || input.DeliveredQty <= 0 ||
            input.AcceptedQty < 0 || input.RejectedQty < 0 || input.AcceptedQty + input.RejectedQty != input.DeliveredQty ||
            string.IsNullOrWhiteSpace(input.UnitCode) || string.IsNullOrWhiteSpace(input.Condition) || input.ConversionFactor <= 0 ||
            Lines.Any(line => line.PurchaseOrderLineId == input.PurchaseOrderLineId))
            throw Error("receipt_line_invalid", "Each PO line may appear once and its quantity values must be valid.");
        if (input.RejectedQty > 0 && string.IsNullOrWhiteSpace(input.RejectionReason))
            throw Error("receipt_rejection_reason_required", "A rejection reason is required when any quantity is rejected.");
        Lines.Add(new GoodsReceiptLine(Guid.CreateVersion7(), Id, TenantId, Lines.Count + 1, input));
    }

    private void AddAttachment(GoodsReceiptAttachmentInput input)
    {
        if (input.FileId == Guid.Empty || input.Kind is not (GoodsReceiptAttachmentKind.DeliveredGoods or GoodsReceiptAttachmentKind.DeliveryNote or GoodsReceiptAttachmentKind.RejectedGoods or GoodsReceiptAttachmentKind.Other) ||
            input.LineNo.HasValue && Lines.All(line => line.LineNo != input.LineNo.Value))
            throw Error("receipt_attachment_invalid", "The receipt attachment reference is invalid.");
        Guid? lineId = input.LineNo is int lineNo ? Lines.Single(line => line.LineNo == lineNo).Id : null;
        if (Attachments.Any(a => a.FileId == input.FileId && a.GoodsReceiptLineId == lineId && a.Kind == input.Kind)) return;
        Attachments.Add(new GoodsReceiptAttachment(Guid.CreateVersion7(), Id, TenantId, input, lineId));
    }

    private void EnsureDraft() { if (Status != GoodsReceiptStatus.Draft) throw Error("grn_not_draft", "Only a draft receipt can be edited or posted."); }
    private void Touch(Guid actorId, DateTimeOffset now) { UpdatedAt = now.UtcDateTime; UpdatedBy = actorId; }
    private static DomainRuleViolation Error(string code, string message) => new($"procurement.{code}", message);
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class GoodsReceiptLine : ITenantScopedEntity
{
    private GoodsReceiptLine() { }
    internal GoodsReceiptLine(Guid id, Guid receiptId, TenantId tenantId, int lineNo, GoodsReceiptLineInput input)
    {
        Id = id; GoodsReceiptId = receiptId; TenantId = tenantId; LineNo = lineNo;
        PurchaseOrderLineId = input.PurchaseOrderLineId; PurchaseOrderLineNo = input.PurchaseOrderLineNo;
        DeliveredQty = input.DeliveredQty; AcceptedQty = input.AcceptedQty; RejectedQty = input.RejectedQty;
        UnitCode = input.UnitCode.Trim().ToUpperInvariant(); OriginalUnitCode = input.OriginalUnitCode?.Trim().ToUpperInvariant();
        ConversionFactor = input.ConversionFactor; Condition = input.Condition.Trim().ToLowerInvariant();
        RejectionReason = Clean(input.RejectionReason); BatchRef = Clean(input.BatchRef); ExpiryDate = input.ExpiryDate; Note = Clean(input.Note);
        ToleranceDecision = GoodsReceiptToleranceDecision.Within;
    }
    public Guid Id { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public TenantId TenantId { get; set; }
    public int LineNo { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public int PurchaseOrderLineNo { get; private set; }
    public decimal DeliveredQty { get; private set; }
    public decimal AcceptedQty { get; private set; }
    public decimal RejectedQty { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public string? OriginalUnitCode { get; private set; }
    public decimal ConversionFactor { get; private set; }
    public string Condition { get; private set; } = string.Empty;
    public string? RejectionReason { get; private set; }
    public GoodsReceiptToleranceDecision ToleranceDecision { get; private set; }
    public decimal? AcceptedUnitPrice { get; private set; }
    public decimal? AcceptedAmount { get; private set; }
    public string? BatchRef { get; private set; }
    public DateOnly? ExpiryDate { get; private set; }
    public string? Note { get; private set; }
    internal void MarkPosted(decimal price, decimal discountPct) { AcceptedUnitPrice = price; AcceptedAmount = Round(AcceptedQty * price * (1m - discountPct / 100m)); }
    internal void MarkOverAccepted(decimal price, decimal discountPct) { MarkPosted(price, discountPct); ToleranceDecision = GoodsReceiptToleranceDecision.OverAcceptedWithPermission; }
    internal void MarkUnderNoted(decimal price, decimal discountPct)
    { MarkPosted(price, discountPct); ToleranceDecision = GoodsReceiptToleranceDecision.UnderNoted; }
    private static decimal Round(decimal n) => Math.Round(n, 4, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed class GoodsReceiptAttachment : ITenantScopedEntity
{
    private GoodsReceiptAttachment() { }
    internal GoodsReceiptAttachment(Guid id, Guid receiptId, TenantId tenantId, GoodsReceiptAttachmentInput input, Guid? lineId)
    { Id = id; GoodsReceiptId = receiptId; TenantId = tenantId; GoodsReceiptLineId = lineId; FileId = input.FileId; Kind = input.Kind; TakenAt = input.TakenAt; GpsJson = input.GpsJson; }
    public Guid Id { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public Guid? GoodsReceiptLineId { get; private set; }
    public Guid FileId { get; private set; }
    public TenantId TenantId { get; set; }
    public string Kind { get; private set; } = string.Empty;
    public DateTimeOffset? TakenAt { get; private set; }
    public string? GpsJson { get; private set; }
}

public sealed record GoodsReceiptLineInput(Guid PurchaseOrderLineId, int PurchaseOrderLineNo,
    decimal DeliveredQty, decimal AcceptedQty, decimal RejectedQty, string UnitCode, string Condition,
    string? RejectionReason = null, string? OriginalUnitCode = null, decimal ConversionFactor = 1m,
    string? BatchRef = null, DateOnly? ExpiryDate = null, string? Note = null);
public sealed record GoodsReceiptAttachmentInput(Guid FileId, int? LineNo, string Kind,
    DateTimeOffset? TakenAt = null, string? GpsJson = null);
public sealed record GoodsReceiptPoLineSnapshot(Guid Id, int LineNo, decimal OrderedQty, string UnitCode,
    decimal UnitPrice, decimal DiscountPct, decimal OverTolerancePct);
