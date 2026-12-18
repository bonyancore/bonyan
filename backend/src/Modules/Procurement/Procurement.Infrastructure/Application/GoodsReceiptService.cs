using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Construction.Procurement.Infrastructure.Application;

internal sealed class GoodsReceiptService(
    ProcurementDbContext db,
    ITenantContext tenantContext,
    IClock clock,
    ICostPeriodGuard? periodGuard = null,
    IFileEvidenceGateway? fileEvidence = null,
    IProcurementDocumentGateway? documents = null,
    IUnitConverter? units = null,
    ISupplierInvoiceService? invoiceMatcher = null,
    ILogger<GoodsReceiptService>? logger = null) : IGoodsReceiptService
{
    public async Task<Result<GoodsReceiptDetails>> CreateAsync(Guid actorId, CreateGoodsReceiptRequest request,
        CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptDetails>();
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty || request.PurchaseOrderId == Guid.Empty)
            return Fail<GoodsReceiptDetails>("receipt_input_invalid", "Receipt actor, project and PO are required.");

        var order = await LoadOrderAsync(request.PurchaseOrderId, tracked: false, ct).ConfigureAwait(false);
        if (order is null) return NotFound<GoodsReceiptDetails>("purchase_order_not_found", "The purchase order was not found.");
        var version = order.Versions.SingleOrDefault(item => item.VersionNo == order.CurrentVersionNo);
        if (order.Status is not (PurchaseOrderStatus.Issued or PurchaseOrderStatus.Acknowledged or
                PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received) || version?.Status != PurchaseOrderVersionStatus.Issued)
            return Conflict<GoodsReceiptDetails>("purchase_order_not_issued", "Goods can only be received against an issued purchase order.");
        if (request.ProjectId != order.ProjectId)
            return Fail<GoodsReceiptDetails>("purchase_order_project_mismatch", "The purchase order belongs to a different project.");

        var converted = await ConvertLinesAsync(request.Lines, version.Lines, ct).ConfigureAwait(false);
        if (converted.IsFailure) return Result.Failure<GoodsReceiptDetails>(converted.Error);

        var replay = await db.GoodsReceipts.AsNoTracking().Include(item => item.Lines).Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.ClientRef == request.ClientRef, ct).ConfigureAwait(false);
        if (replay is not null)
            return MatchesCreateRequest(replay, request, converted.Value)
                ? Result.Success(ToDetails(replay))
                : Conflict<GoodsReceiptDetails>("receipt_client_ref_reused", "This client reference was already used for a different receipt payload.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var attachments = MapAttachments(request.Attachments);
            var fileError = await VerifyAttachmentsAsync(attachments, transaction, ct).ConfigureAwait(false);
            if (fileError is not null) return Result.Failure<GoodsReceiptDetails>(fileError);
            var receipt = GoodsReceipt.CreateDraft(Guid.CreateVersion7(), tenantContext.Current,
                request.ClientRef, request.ProjectId, order.Id, version.Id, order.SupplierId,
                request.ReceiptDate, request.DeliveryNoteNo, request.VehicleRef, request.ReceivedBy,
                request.SiteZoneId, request.DeviceCapturedAt, request.Comment, actorId,
                clock.UtcNow, converted.Value, attachments);
            db.GoodsReceipts.Add(receipt);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(receipt));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<GoodsReceiptDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException ex) when (IsConstraintViolation(ex))
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Conflict<GoodsReceiptDetails>("receipt_duplicate", "The client reference or delivery note is already registered.");
        }
    }

    public async Task<Result<GoodsReceiptDetails>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptDetails>();
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(item => item.Lines).Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        return receipt is null ? NotFound<GoodsReceiptDetails>("goods_receipt_not_found", "The goods receipt was not found.")
            : Result.Success(ToDetails(receipt));
    }

    public async Task<Result<GoodsReceiptListPage>> ListAsync(Guid projectId, Guid? purchaseOrderId,
        DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptListPage>();
        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 200 ||
            fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
            return Fail<GoodsReceiptListPage>("receipt_list_filter_invalid", "Project, date range and pagination values are invalid.");

        var query = db.GoodsReceipts.AsNoTracking().Where(item => item.ProjectId == projectId);
        if (purchaseOrderId is Guid poId) query = query.Where(item => item.PurchaseOrderId == poId);
        if (fromDate is DateOnly from) query = query.Where(item => item.ReceiptDate >= from);
        if (toDate is DateOnly to) query = query.Where(item => item.ReceiptDate <= to);
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query.Include(item => item.Lines).Include(item => item.Attachments)
            .OrderByDescending(item => item.ReceiptDate).ThenByDescending(item => item.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct).ConfigureAwait(false);
        return Result.Success(new GoodsReceiptListPage(items.Select(ToDetails).ToArray(), page, pageSize, totalCount));
    }

    public async Task<Result<GoodsReceiptDetails>> UpdateAsync(Guid id, Guid actorId,
        UpdateGoodsReceiptRequest request, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptDetails>();
        if (actorId == Guid.Empty || request is null)
            return Fail<GoodsReceiptDetails>("receipt_input_invalid", "A valid actor and update body are required.");
        var receipt = await db.GoodsReceipts.Include(item => item.Lines).Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (receipt is null) return NotFound<GoodsReceiptDetails>("goods_receipt_not_found", "The goods receipt was not found.");
        var version = await db.PurchaseOrderVersions.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == receipt.PurchaseOrderVersionId, ct).ConfigureAwait(false);
        if (version is null) return Conflict<GoodsReceiptDetails>("purchase_order_version_missing", "The receipt's purchase order version is unavailable.");
        var converted = await ConvertLinesAsync(request.Lines, version.Lines, ct).ConfigureAwait(false);
        if (converted.IsFailure) return Result.Failure<GoodsReceiptDetails>(converted.Error);
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var attachments = MapAttachments(request.Attachments);
            var fileError = await VerifyAttachmentsAsync(attachments, transaction, ct).ConfigureAwait(false);
            if (fileError is not null) return Result.Failure<GoodsReceiptDetails>(fileError);
            receipt.ReplaceDraft(request.ReceiptDate, request.DeliveryNoteNo, request.VehicleRef,
                request.ReceivedBy, request.Comment, actorId, clock.UtcNow, converted.Value, attachments);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(receipt));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<GoodsReceiptDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<GoodsReceiptDetails>> PostAsync(Guid id, Guid actorId, bool mayAcceptOver,
        string? acceptOverReason, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptDetails>();
        if (periodGuard is null || documents is null)
            return DependencyMissing<GoodsReceiptDetails>("Posting requires Cost period control and Platform numbering.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var receipt = await db.GoodsReceipts.Include(item => item.Lines).Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (receipt is null) return NotFound<GoodsReceiptDetails>("goods_receipt_not_found", "The goods receipt was not found.");
        try
        {
            if (!await LockPurchaseOrderAsync(receipt.PurchaseOrderId, ct).ConfigureAwait(false))
                return NotFound<GoodsReceiptDetails>("purchase_order_not_found", "The receipt's purchase order was not found.");
            var periodOpen = await periodGuard.IsOpenAsync(receipt.ProjectId, receipt.ReceiptDate, ct).ConfigureAwait(false);
            var fileError = await VerifyAttachmentsAsync(receipt.Attachments.Select(item => item.FileId).Distinct(), transaction, ct).ConfigureAwait(false);
            if (fileError is not null) return Result.Failure<GoodsReceiptDetails>(fileError);
            var version = await db.PurchaseOrderVersions.Include(item => item.Lines)
                .SingleOrDefaultAsync(item => item.Id == receipt.PurchaseOrderVersionId, ct).ConfigureAwait(false);
            if (version is null || version.Status is not (PurchaseOrderVersionStatus.Issued or PurchaseOrderVersionStatus.Superseded))
                return Conflict<GoodsReceiptDetails>("purchase_order_version_not_issued", "The receipt does not reference an issued PO version.");
            var poLines = version.Lines.ToDictionary(line => line.Id, line => new GoodsReceiptPoLineSnapshot(
                line.Id, line.LineNo, line.Quantity, line.UnitCode, line.UnitPrice, line.DiscountPct,
                ProcurementToleranceDefaults.ReceiptOverDeliveryPct));
            var lineIds = receipt.Lines.Select(line => line.PurchaseOrderLineId).ToArray();
            var accepted = await db.GoodsReceipts.Where(item => item.Id != id && item.PurchaseOrderId == receipt.PurchaseOrderId && item.Status == GoodsReceiptStatus.Posted)
                .SelectMany(item => item.Lines).Where(line => lineIds.Contains(line.PurchaseOrderLineId))
                .GroupBy(line => line.PurchaseOrderLineId).Select(group => new { Id = group.Key, Qty = group.Sum(line => line.AcceptedQty) })
                .ToDictionaryAsync(group => group.Id, group => group.Qty, ct).ConfigureAwait(false);
            var number = await documents.AllocateDocumentNumberAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(), "PRC_GRN", receipt.Id, ct).ConfigureAwait(false);
            receipt.Post(number, actorId, clock.UtcNow, periodOpen, requireReceiptEvidence: true,
                mayAcceptOver, acceptOverReason, poLines, accepted);
            var events = receipt.DrainIntegrationEvents();
            Publish(events, receipt.ProjectId, actorId);
            await RecordPurchaseRequestReceiptsAsync(receipt, ct).ConfigureAwait(false);
            await ApplyReceiptToPurchaseOrderAsync(receipt, publishSign: 1, actorId, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            await transaction.DisposeAsync().ConfigureAwait(false);
            try
            {
                await RematchInvoicesWaitingForReceiptAsync(receipt.PurchaseOrderId, actorId, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger?.LogError(ex, "Supplier invoice rematching failed after goods receipt {GoodsReceiptId} posted.", receipt.Id);
            }
            return Result.Success(ToDetails(receipt));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<GoodsReceiptDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException ex) when (IsConstraintViolation(ex))
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Conflict<GoodsReceiptDetails>("receipt_duplicate_delivery_note", "This supplier delivery note is already posted.");
        }
    }

    public async Task<Result<GoodsReceiptDetails>> ReverseAsync(Guid id, Guid actorId,
        ReverseGoodsReceiptRequest request, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptDetails>();
        if (periodGuard is null)
            return DependencyMissing<GoodsReceiptDetails>("Reversal requires Cost period control.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var receipt = await db.GoodsReceipts.Include(item => item.Lines).Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (receipt is null) return NotFound<GoodsReceiptDetails>("goods_receipt_not_found", "The goods receipt was not found.");
        try
        {
            if (!await LockPurchaseOrderAsync(receipt.PurchaseOrderId, ct).ConfigureAwait(false))
                return NotFound<GoodsReceiptDetails>("purchase_order_not_found", "The receipt's purchase order was not found.");
            var periodOpen = await periodGuard.IsOpenAsync(receipt.ProjectId, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime), ct).ConfigureAwait(false);
            var lineIds = receipt.Lines.Select(line => line.PurchaseOrderLineId).ToArray();
            var accepted = await db.GoodsReceipts.Where(item => item.PurchaseOrderId == receipt.PurchaseOrderId && item.Status == GoodsReceiptStatus.Posted)
                .SelectMany(item => item.Lines).Where(line => lineIds.Contains(line.PurchaseOrderLineId))
                .GroupBy(line => line.PurchaseOrderLineId).Select(group => new { Id = group.Key, Qty = group.Sum(line => line.AcceptedQty) })
                .ToDictionaryAsync(group => group.Id, group => group.Qty, ct).ConfigureAwait(false);
            var invoiced = await db.SupplierInvoices.Where(item => item.PurchaseOrderId == receipt.PurchaseOrderId &&
                    item.Status != SupplierInvoiceStatus.Cancelled && item.Status != SupplierInvoiceStatus.Reversed)
                .SelectMany(item => item.Lines).Where(line => lineIds.Contains(line.PurchaseOrderLineId))
                .GroupBy(line => line.PurchaseOrderLineId).Select(group => new { Id = group.Key, Qty = group.Sum(line => line.Quantity) })
                .ToDictionaryAsync(group => group.Id, group => group.Qty, ct).ConfigureAwait(false);
            receipt.Reverse(request?.Reason ?? string.Empty, actorId, clock.UtcNow, periodOpen, accepted, invoiced);
            var events = receipt.DrainIntegrationEvents();
            Publish(events, receipt.ProjectId, actorId);
            await ApplyReceiptToPurchaseOrderAsync(receipt, publishSign: -1, actorId, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(receipt));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<GoodsReceiptDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<GoodsReceiptDetails>> DiscardAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<GoodsReceiptDetails>();
        var receipt = await db.GoodsReceipts.Include(item => item.Lines).Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (receipt is null) return NotFound<GoodsReceiptDetails>("goods_receipt_not_found", "The goods receipt was not found.");
        try
        {
            receipt.Discard(actorId, clock.UtcNow);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(receipt));
        }
        catch (DomainRuleViolation ex) { return Result.Failure<GoodsReceiptDetails>(Error.Validation(ex.Code, ex.Message)); }
    }

    private async Task<PurchaseOrder?> LoadOrderAsync(Guid id, bool tracked, CancellationToken ct)
    {
        IQueryable<PurchaseOrder> query = db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines);
        if (!tracked) query = query.AsNoTracking();
        return await query.SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
    }

    private async Task<bool> LockPurchaseOrderAsync(Guid purchaseOrderId, CancellationToken ct)
    {
        var tenantId = tenantContext.Current.Value;
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.purchase_orders WHERE tenant_id = {tenantId} AND id = {purchaseOrderId} FOR UPDATE")
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return locked != Guid.Empty;
    }

    private async Task RematchInvoicesWaitingForReceiptAsync(Guid purchaseOrderId, Guid actorId, CancellationToken ct)
    {
        if (invoiceMatcher is null) return;
        var invoiceIds = await db.SupplierInvoices.Where(item => item.PurchaseOrderId == purchaseOrderId &&
                (item.Status == SupplierInvoiceStatus.Draft || item.Status == SupplierInvoiceStatus.RequiresReview) &&
                item.Lines.Any(line => line.MatchResult == InvoiceMatchLineResult.NoReceipt ||
                    line.MatchResult == InvoiceMatchLineResult.ReceiptNotAccepted))
            .Select(item => item.Id).ToArrayAsync(ct).ConfigureAwait(false);
        foreach (var invoiceId in invoiceIds)
            await invoiceMatcher.MatchAsync(invoiceId, actorId, ct).ConfigureAwait(false);
    }

    private async Task<Result<IReadOnlyList<GoodsReceiptLineInput>>> ConvertLinesAsync(
        IReadOnlyList<CreateGoodsReceiptLine> requestLines, IReadOnlyCollection<PurchaseOrderLine> poLines, CancellationToken ct)
    {
        if (requestLines is null || requestLines.Count == 0)
            return Result.Failure<IReadOnlyList<GoodsReceiptLineInput>>(Error.Validation("procurement.receipt_lines_required", "A goods receipt needs at least one line."));
        var poById = poLines.ToDictionary(line => line.Id);
        var result = new List<GoodsReceiptLineInput>(requestLines.Count);
        foreach (var input in requestLines)
        {
            if (input is null || !poById.TryGetValue(input.PurchaseOrderLineId, out var poLine) || poLine.LineNo != input.PurchaseOrderLineNo)
                return Result.Failure<IReadOnlyList<GoodsReceiptLineInput>>(Error.Validation("procurement.po_line_not_found", "A receipt line must refer to a line from the selected issued PO version."));
            var originalUnit = input.UnitCode?.Trim().ToUpperInvariant() ?? string.Empty;
            var targetUnit = poLine.UnitCode;
            var factor = 1m;
            if (!string.Equals(originalUnit, targetUnit, StringComparison.OrdinalIgnoreCase))
            {
                if (units is null) return Result.Failure<IReadOnlyList<GoodsReceiptLineInput>>(Error.Failure("procurement.unit_converter_unavailable", "Unit conversion is not available; receipt quantities cannot be converted safely."));
                var factorResult = await units.ConvertAsync(1m, originalUnit, targetUnit, poLine.MaterialId, ct).ConfigureAwait(false);
                if (factorResult.IsFailure) return Result.Failure<IReadOnlyList<GoodsReceiptLineInput>>(factorResult.Error);
                factor = factorResult.Value;
            }
            var delivered = Math.Round(input.DeliveredQty * factor, 4, MidpointRounding.AwayFromZero);
            var accepted = Math.Round(input.AcceptedQty * factor, 4, MidpointRounding.AwayFromZero);
            var rejected = Math.Round(input.RejectedQty * factor, 4, MidpointRounding.AwayFromZero);
            result.Add(new GoodsReceiptLineInput(input.PurchaseOrderLineId, input.PurchaseOrderLineNo,
                delivered, accepted, rejected, targetUnit, input.Condition, input.RejectionReason,
                string.Equals(originalUnit, targetUnit, StringComparison.OrdinalIgnoreCase) ? null : originalUnit,
                factor, input.BatchRef, input.ExpiryDate, input.Note));
        }
        return Result.Success<IReadOnlyList<GoodsReceiptLineInput>>(result);
    }

    private async Task<Error?> VerifyAttachmentsAsync(IEnumerable<GoodsReceiptAttachmentInput> attachments,
        IDbContextTransaction transaction, CancellationToken ct) =>
        await VerifyAttachmentsAsync(attachments.Select(item => item.FileId), transaction, ct).ConfigureAwait(false);

    private async Task<Error?> VerifyAttachmentsAsync(IEnumerable<Guid> fileIds,
        IDbContextTransaction transaction, CancellationToken ct)
    {
        var ids = fileIds.Distinct().ToArray();
        if (ids.Length == 0) return null;
        if (fileEvidence is null) return Error.Failure("procurement.file_evidence_unavailable", "File evidence verification is unavailable; attachments cannot be trusted.");
        foreach (var fileId in ids)
        {
            var state = await fileEvidence.GetStateAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(), fileId, ct).ConfigureAwait(false);
            if (state is null || !state.IsUsableAsEvidence)
                return Error.Validation("procurement.receipt_attachment_unusable", "An attachment is missing, quarantined or has not passed the file scan.");
        }
        return null;
    }

    private async Task ApplyReceiptToPurchaseOrderAsync(GoodsReceipt receipt, int publishSign, Guid actorId, CancellationToken ct)
    {
        var order = await LoadOrderAsync(receipt.PurchaseOrderId, tracked: true, ct).ConfigureAwait(false);
        if (order is null)
            return;

        var now = clock.UtcNow;
        var deltas = receipt.Lines
            .Where(line => line.AcceptedQty > 0m)
            .GroupBy(line => line.PurchaseOrderLineId)
            .ToDictionary(group => group.Key, group => publishSign * group.Sum(line => line.AcceptedQty));
        await new PurchaseOrderBalanceUpdater(db).ApplyReceiptAsync(order, deltas, now, ct).ConfigureAwait(false);

        var version = order.CurrentVersion;
        var lineIds = version.Lines.Select(line => line.Id).ToArray();
        var acceptedElsewhere = await db.GoodsReceipts
            .Where(item => item.Id != receipt.Id && item.PurchaseOrderId == order.Id && item.Status == GoodsReceiptStatus.Posted)
            .SelectMany(item => item.Lines)
            .Where(line => lineIds.Contains(line.PurchaseOrderLineId))
            .GroupBy(line => line.PurchaseOrderLineId)
            .Select(group => new { Id = group.Key, Qty = group.Sum(line => line.AcceptedQty) })
            .ToDictionaryAsync(group => group.Id, group => group.Qty, ct).ConfigureAwait(false);
        if (publishSign > 0)
        {
            foreach (var (lineId, qty) in deltas)
                acceptedElsewhere[lineId] = acceptedElsewhere.GetValueOrDefault(lineId) + qty;
        }

        var allReceived = version.Lines.All(line =>
            acceptedElsewhere.GetValueOrDefault(line.Id) >= line.Quantity - 0.00005m);
        var anyAccepted = version.Lines.Any(line => acceptedElsewhere.GetValueOrDefault(line.Id) > 0.00005m);
        order.RecordReceiptProgress(allReceived, anyAccepted, actorId, now);
    }

    private async Task RecordPurchaseRequestReceiptsAsync(GoodsReceipt receipt, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == receipt.PurchaseOrderId, ct).ConfigureAwait(false);
        if (order?.SourcePurchaseRequestId is not { } requestId)
            return;

        var request = await db.PurchaseRequests.Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == requestId, ct).ConfigureAwait(false);
        if (request is null)
            return;

        foreach (var line in receipt.Lines.Where(item => item.AcceptedQty > 0m))
        {
            var poLine = await db.PurchaseOrderLines.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == line.PurchaseOrderLineId, ct).ConfigureAwait(false);
            if (poLine?.PurchaseRequestLineId is not { } itemId)
                continue;

            var requestItem = request.Items.FirstOrDefault(item => item.Id == itemId);
            if (requestItem is null || requestItem.Status is not (PurchaseRequestItemStatus.Ordered or PurchaseRequestItemStatus.PartlyDelivered))
                continue;

            request.RecordItemReceipt(itemId, new Quantity(line.AcceptedQty, requestItem.RequestedQuantity.Unit));
        }
    }

    private void Publish(IReadOnlyList<object> events, Guid projectId, Guid actorId)
    {
        var outbox = new EfOutboxWriter(db, tenantContext, clock);
        foreach (var item in events)
        {
            switch (item)
            {
                case GoodsReceiptPostedV1 posted: outbox.Publish(posted, projectId, actorId); break;
                case GoodsReceiptReversedV1 reversed: outbox.Publish(reversed, projectId, actorId); break;
            }
        }
    }

    private static GoodsReceiptAttachmentInput[] MapAttachments(IReadOnlyList<GoodsReceiptAttachmentRequest>? attachments) =>
        (attachments ?? []).Select(item => new GoodsReceiptAttachmentInput(item.FileId, item.LineNo, item.Kind, item.TakenAt, item.GpsJson)).ToArray();

    private static bool MatchesCreateRequest(GoodsReceipt receipt, CreateGoodsReceiptRequest request,
        IReadOnlyList<GoodsReceiptLineInput> lines)
    {
        if (receipt.ProjectId != request.ProjectId || receipt.PurchaseOrderId != request.PurchaseOrderId ||
            receipt.ReceiptDate != request.ReceiptDate || receipt.ReceivedBy != request.ReceivedBy ||
            receipt.SiteZoneId != request.SiteZoneId || receipt.DeviceCapturedAt != request.DeviceCapturedAt ||
            !string.Equals(receipt.DeliveryNoteNo, Clean(request.DeliveryNoteNo), StringComparison.Ordinal) ||
            !string.Equals(receipt.VehicleRef, Clean(request.VehicleRef), StringComparison.Ordinal) ||
            !string.Equals(receipt.Comment, Clean(request.Comment), StringComparison.Ordinal) || receipt.Lines.Count != lines.Count)
            return false;

        var persistedLines = receipt.Lines.OrderBy(line => line.LineNo).ToArray();
        for (var index = 0; index < lines.Count; index++)
        {
            var left = persistedLines[index];
            var right = lines[index];
            if (left.PurchaseOrderLineId != right.PurchaseOrderLineId || left.PurchaseOrderLineNo != right.PurchaseOrderLineNo ||
                left.DeliveredQty != right.DeliveredQty || left.AcceptedQty != right.AcceptedQty || left.RejectedQty != right.RejectedQty ||
                !string.Equals(left.UnitCode, right.UnitCode, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(left.Condition, right.Condition.Trim().ToLowerInvariant(), StringComparison.Ordinal) ||
                !string.Equals(left.RejectionReason, Clean(right.RejectionReason), StringComparison.Ordinal) ||
                !string.Equals(left.OriginalUnitCode, Clean(right.OriginalUnitCode)?.ToUpperInvariant(), StringComparison.Ordinal) ||
                left.ConversionFactor != right.ConversionFactor || !string.Equals(left.BatchRef, Clean(right.BatchRef), StringComparison.Ordinal) ||
                left.ExpiryDate != right.ExpiryDate || !string.Equals(left.Note, Clean(right.Note), StringComparison.Ordinal))
                return false;
        }

        var requestedAttachments = MapAttachments(request.Attachments);
        if (receipt.Attachments.Count != requestedAttachments.Length) return false;
        foreach (var attachment in requestedAttachments)
        {
            var expectedLineId = attachment.LineNo is int lineNo ? persistedLines.SingleOrDefault(line => line.LineNo == lineNo)?.Id : null;
            if (!receipt.Attachments.Any(existing => existing.FileId == attachment.FileId && existing.GoodsReceiptLineId == expectedLineId &&
                existing.Kind == attachment.Kind && existing.TakenAt == attachment.TakenAt && existing.GpsJson == attachment.GpsJson))
                return false;
        }
        return true;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static GoodsReceiptDetails ToDetails(GoodsReceipt item) => new(item.Id, item.GrnNumber, item.ClientRef,
        item.ProjectId, item.PurchaseOrderId, item.PurchaseOrderVersionId, item.SupplierId, Snake(item.Status.ToString()),
        item.ReceiptDate, item.DeliveryNoteNo, item.VehicleRef, item.ReceivedBy, item.ReversalReason, item.RowVersion,
        item.Lines.OrderBy(line => line.LineNo).Select(line => new GoodsReceiptLineDetails(line.Id, line.LineNo,
            line.PurchaseOrderLineId, line.PurchaseOrderLineNo, line.DeliveredQty, line.AcceptedQty, line.RejectedQty,
            line.UnitCode, line.OriginalUnitCode, line.Condition, line.RejectionReason, Snake(line.ToleranceDecision.ToString()),
            line.BatchRef, line.ExpiryDate, line.Note)).ToArray(),
        item.Attachments.Select(file => new GoodsReceiptAttachmentDetails(file.Id, file.FileId, file.GoodsReceiptLineId,
            file.Kind, file.TakenAt)).ToArray());

    private bool HasTenant() => tenantContext.HasTenant;
    private static string Snake(string value) => string.Concat(value.Select((ch, i) => char.IsUpper(ch) && i > 0 ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));
    private static bool IsConstraintViolation(DbUpdateException ex) => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };
    private static Result<T> TenantRequired<T>() => Result.Failure<T>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
    private static Result<T> DependencyMissing<T>(string message) => Result.Failure<T>(Error.Failure("procurement.external_dependency_unavailable", message));
    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation($"procurement.{code}", message));
    private static Result<T> NotFound<T>(string code, string message) => Result.Failure<T>(Error.NotFound($"procurement.{code}", message));
    private static Result<T> Conflict<T>(string code, string message) => Result.Failure<T>(Error.Conflict($"procurement.{code}", message));
}
