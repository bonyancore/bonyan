using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Procurement.Infrastructure.Application;

internal sealed class ReturnNoteService(
    ProcurementDbContext db,
    ITenantContext tenantContext,
    IClock clock,
    IProcurementDocumentGateway? documents = null) : IReturnNoteService
{
    public async Task<Result<ReturnNoteDetails>> CreateAsync(Guid actorId, CreateReturnNoteRequest request,
        CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<ReturnNoteDetails>();
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty ||
            request.GoodsReceiptId == Guid.Empty || request.Lines is not { Count: > 0 })
            return Fail<ReturnNoteDetails>("return_note_input_invalid", "Actor, project, goods receipt and lines are required.");

        var receipt = await db.GoodsReceipts.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == request.GoodsReceiptId, ct).ConfigureAwait(false);
        if (receipt is null) return NotFound<ReturnNoteDetails>("goods_receipt_not_found", "The goods receipt was not found.");
        if (receipt.Status != GoodsReceiptStatus.Posted)
            return Conflict<ReturnNoteDetails>("return_note_receipt_not_posted", "A return note needs a posted goods receipt.");
        if (receipt.ProjectId != request.ProjectId)
            return Fail<ReturnNoteDetails>("return_note_project_mismatch", "The goods receipt belongs to a different project.");

        var lines = MapLines(request.Lines, receipt);
        if (lines.IsFailure) return Result.Failure<ReturnNoteDetails>(lines.Error);

        try
        {
            var note = ReturnNote.CreateDraft(Guid.CreateVersion7(), tenantContext.Current, receipt.ProjectId,
                receipt.PurchaseOrderId, receipt.SupplierId, receipt.Id, request.ReturnDate,
                request.Reason, request.Comment, actorId, clock.UtcNow, lines.Value);
            db.ReturnNotes.Add(note);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(note));
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ReturnNoteDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<ReturnNoteDetails>> UpdateAsync(Guid id, Guid actorId, UpdateReturnNoteRequest request,
        CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<ReturnNoteDetails>();
        if (id == Guid.Empty || actorId == Guid.Empty || request is null || request.Lines is not { Count: > 0 })
            return Fail<ReturnNoteDetails>("return_note_input_invalid", "Return note, actor and lines are required.");

        var note = await db.ReturnNotes.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (note is null) return NotFound<ReturnNoteDetails>("return_note_not_found", "The return note was not found.");
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == note.GoodsReceiptId, ct).ConfigureAwait(false);
        if (receipt is null || receipt.Status != GoodsReceiptStatus.Posted)
            return Conflict<ReturnNoteDetails>("return_note_receipt_not_posted", "A return note needs a posted goods receipt.");

        var lines = MapLines(request.Lines, receipt);
        if (lines.IsFailure) return Result.Failure<ReturnNoteDetails>(lines.Error);

        try
        {
            note.ReplaceDraft(request.ReturnDate, request.Reason, request.Comment, actorId, clock.UtcNow, lines.Value);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(note));
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ReturnNoteDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ReturnNoteDetails>(Error.PreconditionFailed("concurrency.precondition_failed", "The return note has changed."));
        }
    }

    public async Task<Result<ReturnNoteDetails>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<ReturnNoteDetails>();
        var note = await db.ReturnNotes.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        return note is null
            ? NotFound<ReturnNoteDetails>("return_note_not_found", "The return note was not found.")
            : Result.Success(ToDetails(note));
    }

    public async Task<Result<ReturnNoteListPage>> ListAsync(Guid projectId, Guid? goodsReceiptId, int page, int pageSize,
        CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<ReturnNoteListPage>();
        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 200)
            return Fail<ReturnNoteListPage>("return_note_list_filter_invalid", "Project and pagination values are invalid.");

        var query = db.ReturnNotes.AsNoTracking().Where(item => item.ProjectId == projectId);
        if (goodsReceiptId is Guid receiptId) query = query.Where(item => item.GoodsReceiptId == receiptId);
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var notes = await query.Include(item => item.Lines).OrderByDescending(item => item.ReturnDate)
            .ThenByDescending(item => item.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .ToArrayAsync(ct).ConfigureAwait(false);
        return Result.Success(new ReturnNoteListPage(notes.Select(ToDetails).ToArray(), page, pageSize, totalCount));
    }

    public async Task<Result<ReturnNoteDetails>> PostAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<ReturnNoteDetails>();
        if (documents is null)
            return Result.Failure<ReturnNoteDetails>(Error.Failure("procurement.external_dependency_unavailable", "Return note posting requires Platform's number series."));

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var note = await db.ReturnNotes.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (note is null) return NotFound<ReturnNoteDetails>("return_note_not_found", "The return note was not found.");
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == note.GoodsReceiptId, ct).ConfigureAwait(false);
        if (receipt is null || receipt.Status != GoodsReceiptStatus.Posted)
            return Conflict<ReturnNoteDetails>("return_note_receipt_not_posted", "A return note needs a posted goods receipt.");

        try
        {
            var accepted = receipt.Lines.ToDictionary(line => line.Id, line => line.AcceptedQty);
            var lineIds = note.Lines.Select(line => line.GoodsReceiptLineId).Distinct().ToArray();
            var alreadyReturned = await (
                    from returnLine in db.ReturnNoteLines
                    join other in db.ReturnNotes on new { TenantId = returnLine.TenantId, NoteId = returnLine.ReturnNoteId } equals new { TenantId = other.TenantId, NoteId = other.Id }
                    where other.GoodsReceiptId == note.GoodsReceiptId && other.Status == ReturnNoteStatus.Posted &&
                          other.Id != note.Id && lineIds.Contains(returnLine.GoodsReceiptLineId)
                    select new { returnLine.GoodsReceiptLineId, returnLine.Quantity })
                .GroupBy(row => row.GoodsReceiptLineId)
                .Select(group => new { Id = group.Key, Qty = group.Sum(row => row.Quantity) })
                .ToDictionaryAsync(group => group.Id, group => group.Qty, ct).ConfigureAwait(false);

            var number = await documents.AllocateDocumentNumberAsync(
                db.Database.GetDbConnection(), transaction.GetDbTransaction(), "PRC_RN", note.Id, ct).ConfigureAwait(false);
            var now = clock.UtcNow;
            var currency = await ResolveOrderCurrencyAsync(note.PurchaseOrderId, ct).ConfigureAwait(false);
            note.Post(number, actorId, now, accepted, alreadyReturned, currency);
            Publish(note.DrainIntegrationEvents(), note.ProjectId, actorId);
            await ApplyBalancesAsync(note, -1m, actorId, now, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(note));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ReturnNoteDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<ReturnNoteDetails>> CancelAsync(Guid id, Guid actorId, CancelReturnNoteRequest request,
        CancellationToken ct = default)
    {
        if (!HasTenant()) return TenantRequired<ReturnNoteDetails>();
        var note = await db.ReturnNotes.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (note is null) return NotFound<ReturnNoteDetails>("return_note_not_found", "The return note was not found.");
        try
        {
            var wasPosted = note.Status == ReturnNoteStatus.Posted;
            var now = clock.UtcNow;
            var currency = await ResolveOrderCurrencyAsync(note.PurchaseOrderId, ct).ConfigureAwait(false);
            note.Cancel(request?.Reason ?? string.Empty, actorId, now, currency);
            Publish(note.DrainIntegrationEvents(), note.ProjectId, actorId);
            if (wasPosted)
                await ApplyBalancesAsync(note, 1m, actorId, now, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(note));
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ReturnNoteDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    private async Task<string> ResolveOrderCurrencyAsync(Guid purchaseOrderId, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.AsNoTracking().Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == purchaseOrderId, ct).ConfigureAwait(false);
        return order?.CurrentVersion.Currency ?? "EGP";
    }

    private void Publish(IReadOnlyList<object> events, Guid projectId, Guid actorId)
    {
        if (events.Count == 0)
            return;
        var outbox = new EfOutboxWriter(db, tenantContext, clock);
        foreach (var item in events)
        {
            switch (item)
            {
                case ReturnNotePostedV1 posted: outbox.Publish(posted, projectId, actorId); break;
                case ReturnNoteCancelledV1 cancelled: outbox.Publish(cancelled, projectId, actorId); break;
            }
        }
    }

    /// <summary>
    /// Applies a return (-1) or a cancelled return (+1) to the PO line balances and recomputes the
    /// receipt status of the order so returned quantities free up the remaining balance (PRC-409).
    /// </summary>
    private async Task ApplyBalancesAsync(ReturnNote note, decimal sign, Guid actorId, DateTimeOffset now, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == note.PurchaseOrderId, ct).ConfigureAwait(false);
        if (order is null)
            return;

        var updater = new PurchaseOrderBalanceUpdater(db);
        await updater.SyncOrderedAsync(order, now, ct).ConfigureAwait(false);
        var deltas = note.Lines
            .GroupBy(line => line.PurchaseOrderLineId)
            .ToDictionary(group => group.Key, group => sign * group.Sum(line => line.Quantity));
        await updater.ApplyReceiptAsync(order, deltas, now, ct).ConfigureAwait(false);

        var balances = await db.PurchaseOrderLineBalances.Where(item => item.PurchaseOrderId == order.Id)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var local in db.PurchaseOrderLineBalances.Local)
        {
            if (local.PurchaseOrderId == order.Id && balances.All(item => item.LineNo != local.LineNo))
                balances.Add(local);
        }

        var anyAccepted = balances.Any(item => item.ReceivedQty > 0.00005m);
        var allReceived = balances.Count > 0 && balances.All(item => item.ReceivedQty >= item.OrderedQty - 0.00005m);
        order.RecordReceiptProgress(allReceived, anyAccepted, actorId, now);
    }

    private static Result<IReadOnlyList<ReturnNoteLineInput>> MapLines(
        IReadOnlyList<CreateReturnNoteLine> requestLines, GoodsReceipt receipt)
    {
        var receiptLines = receipt.Lines.ToDictionary(line => line.Id);
        var result = new List<ReturnNoteLineInput>(requestLines.Count);
        foreach (var line in requestLines)
        {
            if (line is null || !receiptLines.TryGetValue(line.GoodsReceiptLineId, out var receiptLine))
                return Result.Failure<IReadOnlyList<ReturnNoteLineInput>>(Error.Validation(
                    "procurement.return_note_receipt_line_invalid", "Every return line must reference a line on the posted goods receipt."));
            if (receiptLine.PurchaseOrderLineId != line.PurchaseOrderLineId || receiptLine.PurchaseOrderLineNo != line.PurchaseOrderLineNo)
                return Result.Failure<IReadOnlyList<ReturnNoteLineInput>>(Error.Validation(
                    "procurement.return_note_po_line_mismatch", "The return line's purchase-order line does not match the receipt line."));
            result.Add(new ReturnNoteLineInput(receiptLine.Id, receiptLine.PurchaseOrderLineId,
                receiptLine.PurchaseOrderLineNo, line.Quantity, line.UnitCode, line.UnitPrice, line.Note));
        }
        return Result.Success<IReadOnlyList<ReturnNoteLineInput>>(result);
    }

    private static ReturnNoteDetails ToDetails(ReturnNote note) => new(
        note.Id, note.ReturnNumber, note.ProjectId, note.PurchaseOrderId, note.GoodsReceiptId, note.SupplierId,
        Snake(note.Status.ToString()), note.ReturnDate, note.Reason, note.Comment, note.TotalAmount,
        note.CancelReason, note.PostedAt, note.RowVersion,
        note.Lines.OrderBy(line => line.LineNo).Select(line => new ReturnNoteLineDetails(
            line.Id, line.LineNo, line.GoodsReceiptLineId, line.PurchaseOrderLineId, line.PurchaseOrderLineNo,
            line.Quantity, line.UnitCode, line.UnitPrice, line.LineAmount, line.Note)).ToArray());

    private bool HasTenant() => tenantContext.HasTenant;
    private static string Snake(string value) => string.Concat(value.Select((ch, index) =>
        char.IsUpper(ch) && index > 0 ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));
    private static Result<T> TenantRequired<T>() => Result.Failure<T>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation($"procurement.{code}", message));
    private static Result<T> NotFound<T>(string code, string message) => Result.Failure<T>(Error.NotFound($"procurement.{code}", message));
    private static Result<T> Conflict<T>(string code, string message) => Result.Failure<T>(Error.Conflict($"procurement.{code}", message));
}
