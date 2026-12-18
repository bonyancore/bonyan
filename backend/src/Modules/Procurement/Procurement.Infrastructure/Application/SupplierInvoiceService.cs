using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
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
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Procurement.Infrastructure.Application;

internal sealed class SupplierInvoiceService(
    ProcurementDbContext db,
    ITenantContext tenantContext,
    IClock clock,
    IProcurementDocumentGateway? documents = null,
    ICostPeriodGuard? periodGuard = null,
    IUnitConverter? units = null) : ISupplierInvoiceService
{
    public async Task<Result<SupplierInvoiceDetails>> CreateAsync(Guid actorId, CreateSupplierInvoiceRequest request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty || request.PurchaseOrderId == Guid.Empty)
            return Fail<SupplierInvoiceDetails>("supplier_invoice_input_invalid", "Invoice actor, project and purchase order are required.");
        if (request.PrintedGrossAmount is null)
            return Fail<SupplierInvoiceDetails>("supplier_invoice_printed_total_required", "The supplier's printed gross total is required for reconciliation.");
        var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
            .AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.PurchaseOrderId, ct).ConfigureAwait(false);
        if (order is null) return NotFound<SupplierInvoiceDetails>("purchase_order_not_found", "The purchase order was not found.");
        var version = order.Versions.SingleOrDefault(item => item.VersionNo == order.CurrentVersionNo);
        if (order.Status is not (PurchaseOrderStatus.Issued or PurchaseOrderStatus.Acknowledged or
                PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.Received or PurchaseOrderStatus.Invoiced) || version?.Status != PurchaseOrderVersionStatus.Issued)
            return Conflict<SupplierInvoiceDetails>("purchase_order_not_issued", "An invoice can only be registered against an issued purchase order.");
        if (request.ProjectId != order.ProjectId)
            return Fail<SupplierInvoiceDetails>("purchase_order_project_mismatch", "The purchase order belongs to a different project.");
        if (request.Lines is not { Count: > 0 } || request.Lines.Any(line => line is null ||
                !version.Lines.Any(poLine => poLine.Id == line.PurchaseOrderLineId && poLine.LineNo == line.PurchaseOrderLineNo)))
            return Fail<SupplierInvoiceDetails>("invoice_po_lines_invalid", "Every invoice line must reference a line in the current PO version.");

        if (!string.Equals(request.Currency, version.Currency, StringComparison.OrdinalIgnoreCase))
            return Fail<SupplierInvoiceDetails>("invoice_currency_mismatch", "The invoice currency must match the issued PO currency.");

        var normalizedLines = new List<SupplierInvoiceLineInput>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            var poLine = version.Lines.Single(item => item.Id == line.PurchaseOrderLineId);
            var originalUnit = line.UnitCode?.Trim().ToUpperInvariant() ?? string.Empty;
            var targetUnit = poLine.UnitCode.Trim().ToUpperInvariant();
            var conversionFactor = 1m;
            if (!string.Equals(originalUnit, targetUnit, StringComparison.Ordinal))
            {
                if (units is null)
                    return Result.Failure<SupplierInvoiceDetails>(Error.Failure("procurement.unit_converter_unavailable", "Invoice units cannot be converted safely without the Core unit converter."));
                var converted = await units.ConvertAsync(1m, originalUnit, targetUnit, poLine.MaterialId, ct).ConfigureAwait(false);
                if (converted.IsFailure) return Result.Failure<SupplierInvoiceDetails>(converted.Error);
                conversionFactor = converted.Value;
                if (conversionFactor <= 0m)
                    return Fail<SupplierInvoiceDetails>("invoice_unit_conversion_invalid", "The invoice unit conversion factor must be positive.");
            }
            normalizedLines.Add(new SupplierInvoiceLineInput(line.PurchaseOrderLineId, line.PurchaseOrderLineNo,
                line.Description, Math.Round(line.Quantity * conversionFactor, 4, MidpointRounding.AwayFromZero),
                targetUnit, Math.Round(line.UnitPrice / conversionFactor, 4, MidpointRounding.AwayFromZero),
                line.TaxRatePct, string.Equals(originalUnit, targetUnit, StringComparison.Ordinal) ? null : originalUnit,
                conversionFactor));
        }

        var supplier = await db.SupplierProfiles.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PartyId == order.SupplierId, ct).ConfigureAwait(false);
        if (supplier is null)
            return Conflict<SupplierInvoiceDetails>("supplier_profile_unavailable", "The supplier profile is unavailable.");
        var paymentTermsCode = string.IsNullOrWhiteSpace(version.PaymentTermsCode)
            ? supplier.PaymentTermsCode
            : version.PaymentTermsCode;
        var creditDays = string.IsNullOrWhiteSpace(version.PaymentTermsCode) && supplier.CreditDays.HasValue
            ? supplier.CreditDays.Value
            : version.CreditDays;
        var dueDateBase = request.InvoiceDate;
        if (paymentTermsCode?.EndsWith("_receipt", StringComparison.OrdinalIgnoreCase) == true)
        {
            var lastReceiptDate = await db.GoodsReceipts.Where(item => item.PurchaseOrderId == order.Id && item.Status == GoodsReceiptStatus.Posted)
                .MaxAsync(item => (DateOnly?)item.ReceiptDate, ct).ConfigureAwait(false);
            if (!lastReceiptDate.HasValue)
                return Conflict<SupplierInvoiceDetails>("invoice_receipt_terms_without_receipt", "The PO payment terms start when goods are received, but no posted receipt exists yet.");
            dueDateBase = lastReceiptDate.Value;
        }
        var dueDate = dueDateBase.AddDays(creditDays);
        try
        {
            var invoice = SupplierInvoice.CreateDraft(Guid.CreateVersion7(), tenantContext.Current, order.ProjectId,
                order.SupplierId, order.Id, version.Id, request.SupplierInvoiceNumber, request.InvoiceDate,
                dueDate, request.Currency, request.DeductionAmount, request.Comment, actorId,
                clock.UtcNow, normalizedLines, request.PrintedGrossAmount, SupplierInvoiceType.Invoice, null,
                request.WithholdingRatePct, request.StampAmount, request.TaxCode);
            db.SupplierInvoices.Add(invoice);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex) { return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict<SupplierInvoiceDetails>("supplier_invoice_duplicate", "This supplier invoice number has already been registered."); }
    }

    public async Task<Result<SupplierInvoiceDetails>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        var invoice = await db.SupplierInvoices.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        return invoice is null ? NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.")
            : Result.Success(ToDetails(invoice));
    }

    public async Task<Result<SupplierInvoiceListPage>> ListAsync(Guid projectId, Guid? purchaseOrderId,
        string? status, int page, int pageSize, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceListPage>();
        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 200)
            return Fail<SupplierInvoiceListPage>("supplier_invoice_list_filter_invalid", "Project and pagination values are invalid.");
        SupplierInvoiceStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse(status, ignoreCase: true, out SupplierInvoiceStatus parsed))
                return Fail<SupplierInvoiceListPage>("supplier_invoice_status_invalid", "The invoice status filter is invalid.");
            parsedStatus = parsed;
        }

        var query = db.SupplierInvoices.AsNoTracking().Where(item => item.ProjectId == projectId);
        if (purchaseOrderId is Guid poId) query = query.Where(item => item.PurchaseOrderId == poId);
        if (parsedStatus is SupplierInvoiceStatus invoiceStatus) query = query.Where(item => item.Status == invoiceStatus);
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var invoices = await query.Include(item => item.Lines).OrderByDescending(item => item.InvoiceDate)
            .ThenByDescending(item => item.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .ToArrayAsync(ct).ConfigureAwait(false);
        return Result.Success(new SupplierInvoiceListPage(invoices.Select(ToDetails).ToArray(), page, pageSize, totalCount));
    }

    public async Task<Result<SupplierInvoiceDetails>> MatchAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var invoice = await db.SupplierInvoices.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        if (invoice.RegisteredAt is null && documents is null)
            return DependencyMissing<SupplierInvoiceDetails>("Initial invoice registration requires Platform's supplier-invoice number series.");
        try
        {
            if (!await LockPurchaseOrderAsync(invoice.PurchaseOrderId, ct).ConfigureAwait(false))
                return NotFound<SupplierInvoiceDetails>("purchase_order_not_found", "The invoice's purchase order was not found.");
            var registeredAt = invoice.RegisteredAt ?? clock.UtcNow;
            var version = invoice.PurchaseOrderVersionId.HasValue
                ? await db.PurchaseOrderVersions.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == invoice.PurchaseOrderVersionId, ct).ConfigureAwait(false)
                : null;
            if (version is null) return Conflict<SupplierInvoiceDetails>("purchase_order_version_missing", "The invoice's PO version is unavailable.");
            var lineIds = invoice.Lines.Select(line => line.PurchaseOrderLineId).ToArray();
            var received = await db.GoodsReceipts.Where(item => item.PurchaseOrderId == invoice.PurchaseOrderId && item.Status == GoodsReceiptStatus.Posted)
                .SelectMany(item => item.Lines).Where(line => lineIds.Contains(line.PurchaseOrderLineId))
                .GroupBy(line => line.PurchaseOrderLineId).Select(group => new { Id = group.Key, Delivered = group.Sum(line => line.DeliveredQty), Accepted = group.Sum(line => line.AcceptedQty) })
                .ToDictionaryAsync(group => group.Id, ct).ConfigureAwait(false);
            var invoiced = await db.SupplierInvoices.Where(item => item.Id != invoice.Id && item.PurchaseOrderId == invoice.PurchaseOrderId &&
                    item.RegisteredAt < registeredAt && item.Status != SupplierInvoiceStatus.Cancelled &&
                    item.Status != SupplierInvoiceStatus.Reversed)
                .SelectMany(item => item.Lines).Where(line => lineIds.Contains(line.PurchaseOrderLineId) &&
                    (line.MatchResult == InvoiceMatchLineResult.Matched || line.MatchResult == InvoiceMatchLineResult.WithinTolerance))
                .GroupBy(line => line.PurchaseOrderLineId).Select(group => new { Id = group.Key, Qty = group.Sum(line => line.Quantity) })
                .ToDictionaryAsync(group => group.Id, group => group.Qty, ct).ConfigureAwait(false);
            var poLines = version.Lines.ToDictionary(line => line.Id);
            var matches = new Dictionary<Guid, ThreeWayMatchResult>();
            foreach (var line in invoice.Lines)
            {
                if (!poLines.TryGetValue(line.PurchaseOrderLineId, out var poLine) || poLine.LineNo != line.PurchaseOrderLineNo)
                    return Conflict<SupplierInvoiceDetails>("invoice_po_line_stale", "An invoice line no longer matches the selected PO version.");
                var receipt = received.GetValueOrDefault(line.PurchaseOrderLineId);
                matches.Add(line.Id, ThreeWayMatcher.Match(new ThreeWayMatchInput(true, poLine.ReceiptRequired,
                    poLine.Quantity, receipt?.Delivered ?? 0m, receipt?.Accepted ?? 0m,
                    invoiced.GetValueOrDefault(line.PurchaseOrderLineId), line.Quantity,
                    poLine.UnitPrice * (1m - poLine.DiscountPct / 100m), line.UnitPrice,
                    ProcurementToleranceDefaults.InvoiceQuantityPct,
                    ProcurementToleranceDefaults.InvoicePricePct,
                    ProcurementToleranceDefaults.InvoiceAmount,
                    ProcurementToleranceDefaults.ReceiptOverDeliveryPct)));
            }
            var number = invoice.InvoiceNumber ?? await documents!.AllocateDocumentNumberAsync(
                db.Database.GetDbConnection(), transaction.GetDbTransaction(), "PRC_SI", invoice.Id, ct).ConfigureAwait(false);
            invoice.Match(number, version.Id, matches, actorId, registeredAt);
            var events = invoice.DrainIntegrationEvents();
            var outbox = new EfOutboxWriter(db, tenantContext, clock);
            foreach (var evt in events)
            {
                switch (evt)
                {
                    case SupplierInvoiceRegisteredV1 registered: outbox.Publish(registered, invoice.ProjectId, actorId); break;
                    case SupplierInvoiceMatchedV1 matched: outbox.Publish(matched, invoice.ProjectId, actorId); break;
                }
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Conflict<SupplierInvoiceDetails>("supplier_invoice_number_duplicate", "This supplier invoice or Procurement invoice number is already registered.");
        }
    }

    public async Task<Result<SupplierInvoiceDetails>> UpdateAsync(Guid id, Guid actorId,
        UpdateSupplierInvoiceRequest request, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        if (id == Guid.Empty || actorId == Guid.Empty || request is null ||
            request.Lines is not { Count: > 0 } || request.DeductionAmount < 0m ||
            request.PrintedGrossAmount is null)
            return Fail<SupplierInvoiceDetails>("supplier_invoice_update_invalid", "Invoice, actor, valid deduction and at least one line are required.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        if (!await LockInvoiceAsync(id, ct).ConfigureAwait(false))
            return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        var invoice = await db.SupplierInvoices.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");

        var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
            .AsNoTracking().SingleOrDefaultAsync(item => item.Id == invoice.PurchaseOrderId, ct).ConfigureAwait(false);
        var version = order?.Versions.SingleOrDefault(item => item.Id == invoice.PurchaseOrderVersionId)
            ?? order?.Versions.SingleOrDefault(item => item.VersionNo == order.CurrentVersionNo);
        if (order is null || version is null)
            return Conflict<SupplierInvoiceDetails>("purchase_order_version_missing", "The invoice's purchase-order version is unavailable.");

        var normalizedLines = new List<SupplierInvoiceLineInput>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            if (line is null || !version.Lines.Any(poLine => poLine.Id == line.PurchaseOrderLineId && poLine.LineNo == line.PurchaseOrderLineNo))
                return Fail<SupplierInvoiceDetails>("invoice_po_lines_invalid", "Every edited invoice line must reference a line in its original PO version.");
            var poLine = version.Lines.Single(item => item.Id == line.PurchaseOrderLineId);
            var originalUnit = line.UnitCode?.Trim().ToUpperInvariant() ?? string.Empty;
            var targetUnit = poLine.UnitCode.Trim().ToUpperInvariant();
            var conversionFactor = 1m;
            if (!string.Equals(originalUnit, targetUnit, StringComparison.Ordinal))
            {
                if (units is null)
                    return Result.Failure<SupplierInvoiceDetails>(Error.Failure("procurement.unit_converter_unavailable", "Invoice units cannot be converted safely without the Core unit converter."));
                var converted = await units.ConvertAsync(1m, originalUnit, targetUnit, poLine.MaterialId, ct).ConfigureAwait(false);
                if (converted.IsFailure) return Result.Failure<SupplierInvoiceDetails>(converted.Error);
                conversionFactor = converted.Value;
                if (conversionFactor <= 0m)
                    return Fail<SupplierInvoiceDetails>("invoice_unit_conversion_invalid", "The invoice unit conversion factor must be positive.");
            }
            normalizedLines.Add(new SupplierInvoiceLineInput(line.PurchaseOrderLineId, line.PurchaseOrderLineNo,
                line.Description, Math.Round(line.Quantity * conversionFactor, 4, MidpointRounding.AwayFromZero),
                targetUnit, Math.Round(line.UnitPrice / conversionFactor, 4, MidpointRounding.AwayFromZero),
                line.TaxRatePct, string.Equals(originalUnit, targetUnit, StringComparison.Ordinal) ? null : originalUnit,
                conversionFactor));
        }

        try
        {
            invoice.ReplaceForRematch(request.DeductionAmount, request.Comment, normalizedLines, actorId,
                clock.UtcNow, request.PrintedGrossAmount, request.WithholdingRatePct, request.StampAmount, request.TaxCode);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<SupplierInvoiceDetails>(Error.PreconditionFailed("concurrency.precondition_failed", "The supplier invoice has changed."));
        }
    }

    public async Task<Result<SupplierInvoiceDetails>> DisputeAsync(Guid id, Guid actorId,
        DisputeSupplierInvoiceRequest request, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var invoice = await db.SupplierInvoices.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        try
        {
            invoice.Dispute(request?.Reason ?? string.Empty, actorId, clock.UtcNow);
            var events = invoice.DrainIntegrationEvents();
            var outbox = new EfOutboxWriter(db, tenantContext, clock);
            foreach (var evt in events)
                if (evt is SupplierInvoiceDisputedV1 disputed) outbox.Publish(disputed, invoice.ProjectId, actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        { await transaction.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
    }

    public Task<Result<SupplierInvoiceDetails>> PlaceOnHoldAsync(Guid id, Guid actorId,
        SupplierInvoiceReasonRequest request, CancellationToken ct = default) =>
        MutateInvoiceAsync(id, actorId, invoice => invoice.PlaceOnHold(request?.Reason ?? string.Empty, actorId, clock.UtcNow),
            preventActivePayments: false, ct);

    public Task<Result<SupplierInvoiceDetails>> ReleaseHoldAsync(Guid id, Guid actorId, CancellationToken ct = default) =>
        MutateInvoiceAsync(id, actorId, invoice => invoice.ReleaseHold(actorId, clock.UtcNow),
            preventActivePayments: false, ct);

    public Task<Result<SupplierInvoiceDetails>> RejectAsync(Guid id, Guid actorId,
        SupplierInvoiceReasonRequest request, CancellationToken ct = default) =>
        MutateInvoiceAsync(id, actorId, invoice => invoice.Reject(request?.Reason ?? string.Empty, actorId, clock.UtcNow),
            preventActivePayments: true, ct);

    public Task<Result<SupplierInvoiceDetails>> CancelAsync(Guid id, Guid actorId,
        SupplierInvoiceReasonRequest request, CancellationToken ct = default) =>
        MutateInvoiceAsync(id, actorId, invoice => invoice.Cancel(request?.Reason ?? string.Empty, actorId, clock.UtcNow),
            preventActivePayments: true, ct);

    public Task<Result<SupplierInvoiceDetails>> AcceptVarianceAsync(Guid id, Guid actorId,
        AcceptSupplierInvoiceVarianceRequest request, CancellationToken ct = default) =>
        MutateInvoiceAsync(id, actorId,
            invoice => invoice.AcceptVariance(request?.Note ?? string.Empty, actorId, clock.UtcNow),
            preventActivePayments: false, ct);

    public Task<Result<SupplierInvoiceDetails>> ResolveDisputeAsync(Guid id, Guid actorId,
        ResolveSupplierInvoiceDisputeRequest request, CancellationToken ct = default) =>
        MutateInvoiceAsync(id, actorId,
            invoice => invoice.ResolveDispute(request?.Resolution ?? string.Empty, actorId, clock.UtcNow),
            preventActivePayments: false, ct);

    public Task<Result<SupplierInvoiceDetails>> CreateCreditNoteAsync(Guid actorId, Guid originalInvoiceId,
        CreateSupplierInvoiceAdjustmentRequest request, CancellationToken ct = default) =>
        CreateAdjustmentAsync(actorId, originalInvoiceId, request, SupplierInvoiceType.CreditNote, ct);

    public Task<Result<SupplierInvoiceDetails>> CreateDebitNoteAsync(Guid actorId, Guid originalInvoiceId,
        CreateSupplierInvoiceAdjustmentRequest request, CancellationToken ct = default) =>
        CreateAdjustmentAsync(actorId, originalInvoiceId, request, SupplierInvoiceType.DebitNote, ct);

    private async Task<Result<SupplierInvoiceDetails>> CreateAdjustmentAsync(Guid actorId, Guid originalInvoiceId,
        CreateSupplierInvoiceAdjustmentRequest request, SupplierInvoiceType documentType, CancellationToken ct)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        if (actorId == Guid.Empty || originalInvoiceId == Guid.Empty || request is null ||
            request.Lines is not { Count: > 0 } || string.IsNullOrWhiteSpace(request.SupplierInvoiceNumber))
            return Fail<SupplierInvoiceDetails>("supplier_invoice_adjustment_invalid", "Actor, original invoice, number and lines are required.");

        var original = await db.SupplierInvoices.AsNoTracking().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == originalInvoiceId, ct).ConfigureAwait(false);
        if (original is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The original supplier invoice was not found.");
        if (original.DocumentType != SupplierInvoiceType.Invoice)
            return Conflict<SupplierInvoiceDetails>("supplier_invoice_adjustment_original_invalid", "A credit or debit note must reference a supplier invoice.");
        if (original.Status is SupplierInvoiceStatus.Draft or SupplierInvoiceStatus.Cancelled or
            SupplierInvoiceStatus.Rejected or SupplierInvoiceStatus.Reversed)
            return Conflict<SupplierInvoiceDetails>("supplier_invoice_adjustment_original_status", "The original invoice status does not allow a credit or debit note.");

        var version = original.PurchaseOrderVersionId.HasValue
            ? await db.PurchaseOrderVersions.Include(item => item.Lines)
                .SingleOrDefaultAsync(item => item.Id == original.PurchaseOrderVersionId.Value, ct).ConfigureAwait(false)
            : null;
        if (version is null)
            return Conflict<SupplierInvoiceDetails>("purchase_order_version_missing", "The original invoice's PO version is unavailable.");
        if (request.Lines.Any(line => line is null ||
                !version.Lines.Any(poLine => poLine.Id == line.PurchaseOrderLineId && poLine.LineNo == line.PurchaseOrderLineNo)))
            return Fail<SupplierInvoiceDetails>("invoice_po_lines_invalid", "Every adjustment line must reference a line in the original invoice's PO version.");

        var normalizedLines = new List<SupplierInvoiceLineInput>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            var poLine = version.Lines.Single(item => item.Id == line.PurchaseOrderLineId);
            var originalUnit = line.UnitCode?.Trim().ToUpperInvariant() ?? string.Empty;
            var targetUnit = poLine.UnitCode.Trim().ToUpperInvariant();
            var conversionFactor = 1m;
            if (!string.Equals(originalUnit, targetUnit, StringComparison.Ordinal))
            {
                if (units is null)
                    return Result.Failure<SupplierInvoiceDetails>(Error.Failure("procurement.unit_converter_unavailable", "Invoice units cannot be converted safely without the Core unit converter."));
                var converted = await units.ConvertAsync(1m, originalUnit, targetUnit, poLine.MaterialId, ct).ConfigureAwait(false);
                if (converted.IsFailure) return Result.Failure<SupplierInvoiceDetails>(converted.Error);
                conversionFactor = converted.Value;
                if (conversionFactor <= 0m)
                    return Fail<SupplierInvoiceDetails>("invoice_unit_conversion_invalid", "The invoice unit conversion factor must be positive.");
            }
            normalizedLines.Add(new SupplierInvoiceLineInput(line.PurchaseOrderLineId, line.PurchaseOrderLineNo,
                line.Description, Math.Round(line.Quantity * conversionFactor, 4, MidpointRounding.AwayFromZero),
                targetUnit, Math.Round(line.UnitPrice / conversionFactor, 4, MidpointRounding.AwayFromZero),
                line.TaxRatePct, string.Equals(originalUnit, targetUnit, StringComparison.Ordinal) ? null : originalUnit,
                conversionFactor));
        }

        var dueDate = request.InvoiceDate > original.DueDate ? request.InvoiceDate : original.DueDate;
        try
        {
            var note = SupplierInvoice.CreateDraft(Guid.CreateVersion7(), tenantContext.Current, original.ProjectId,
                original.SupplierId, original.PurchaseOrderId, version.Id, request.SupplierInvoiceNumber,
                request.InvoiceDate, dueDate, original.Currency, 0m, request.Comment, actorId,
                clock.UtcNow, normalizedLines, request.PrintedGrossAmount, documentType, original.Id,
                request.WithholdingRatePct, request.StampAmount, request.TaxCode);
            db.SupplierInvoices.Add(note);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(note));
        }
        catch (DomainRuleViolation ex) { return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict<SupplierInvoiceDetails>("supplier_invoice_duplicate", "This supplier invoice number has already been registered."); }
    }

    public async Task<Result<SupplierInvoiceDetails>> SubmitAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        if (documents is null) return DependencyMissing<SupplierInvoiceDetails>("Invoice approval requires Platform's supplier-invoice approval record type.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var invoice = await db.SupplierInvoices.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        try
        {
            var approval = await documents.RequestApprovalAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(),
                actorId, ProcurementDocumentTypes.SupplierInvoice, invoice.Id, invoice.ProjectId,
                invoice.TotalAmount, invoice.Currency, ct).ConfigureAwait(false);
            if (approval.IsFailure) return Result.Failure<SupplierInvoiceDetails>(approval.Error);
            invoice.SubmitForApproval(approval.Value, actorId, clock.UtcNow);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        { await transaction.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
    }

    public async Task<Result<SupplierInvoiceDetails>> ApplyApprovalOutcomeAsync(
        Guid id, Guid approvalInstanceId, bool approved, Guid actorId, string? reason, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        var invoice = await db.SupplierInvoices.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        try
        {
            invoice.ApplyApprovalOutcome(approvalInstanceId, approved, actorId, reason, clock.UtcNow);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<SupplierInvoiceDetails>> PostAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        if (periodGuard is null)
            return DependencyMissing<SupplierInvoiceDetails>("Invoice posting requires Cost period control.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var invoice = await db.SupplierInvoices.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        try
        {
            if (!await periodGuard.IsOpenAsync(invoice.ProjectId, invoice.InvoiceDate, ct).ConfigureAwait(false))
                return Conflict<SupplierInvoiceDetails>("period_closed", "The invoice date falls in a closed accounting period.");
            invoice.Post(actorId, clock.UtcNow);
            var events = invoice.DrainIntegrationEvents();
            var outbox = new EfOutboxWriter(db, tenantContext, clock);
            foreach (var evt in events)
                if (evt is SupplierInvoicePostedV1 posted) outbox.Publish(posted, invoice.ProjectId, actorId);
            var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
                .SingleOrDefaultAsync(item => item.Id == invoice.PurchaseOrderId, ct).ConfigureAwait(false);
            if (order is not null)
            {
                var now = clock.UtcNow;
                order.MarkInvoiced(actorId, now);
                await new PurchaseOrderBalanceUpdater(db).ApplyInvoiceAsync(order, invoice, 1m, now, ct).ConfigureAwait(false);
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        { await transaction.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
    }

    private async Task<bool> LockPurchaseOrderAsync(Guid purchaseOrderId, CancellationToken ct)
    {
        var tenantId = tenantContext.Current.Value;
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.purchase_orders WHERE tenant_id = {tenantId} AND id = {purchaseOrderId} FOR UPDATE")
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return locked != Guid.Empty;
    }

    private async Task<bool> LockInvoiceAsync(Guid invoiceId, CancellationToken ct)
    {
        var tenantId = tenantContext.Current.Value;
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.supplier_invoices WHERE tenant_id = {tenantId} AND id = {invoiceId} FOR UPDATE")
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return locked != Guid.Empty;
    }

    private async Task<Result<SupplierInvoiceDetails>> MutateInvoiceAsync(Guid id, Guid actorId,
        Action<SupplierInvoice> change, bool preventActivePayments, CancellationToken ct)
    {
        if (!tenantContext.HasTenant) return TenantRequired<SupplierInvoiceDetails>();
        if (id == Guid.Empty || actorId == Guid.Empty)
            return Fail<SupplierInvoiceDetails>("supplier_invoice_identity_invalid", "Invoice and actor are required.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        if (!await LockInvoiceAsync(id, ct).ConfigureAwait(false))
            return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        var invoice = await db.SupplierInvoices.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, ct).ConfigureAwait(false);
        if (invoice is null) return NotFound<SupplierInvoiceDetails>("supplier_invoice_not_found", "The supplier invoice was not found.");
        if (preventActivePayments && await db.Payments.AnyAsync(payment =>
                payment.Allocations.Any(allocation => allocation.InvoiceId == id) &&
                (payment.Status == Construction.Procurement.Core.Domain.Payments.PaymentStatus.Scheduled ||
                 payment.Status == Construction.Procurement.Core.Domain.Payments.PaymentStatus.Released), ct).ConfigureAwait(false))
            return Conflict<SupplierInvoiceDetails>("invoice_payment_scheduled", "Cancel or remove the invoice's pending payment allocation before rejecting or cancelling it.");
        try
        {
            change(invoice);
            var outbox = new EfOutboxWriter(db, tenantContext, clock);
            foreach (var evt in invoice.DrainIntegrationEvents())
            {
                switch (evt)
                {
                    case SupplierInvoiceMatchedV1 matched: outbox.Publish(matched, invoice.ProjectId, actorId); break;
                    case SupplierInvoiceDisputedV1 disputed: outbox.Publish(disputed, invoice.ProjectId, actorId); break;
                }
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<SupplierInvoiceDetails>(Error.PreconditionFailed("concurrency.precondition_failed", "The supplier invoice has changed."));
        }
    }

    private static SupplierInvoiceDetails ToDetails(SupplierInvoice item) => new(item.Id, item.InvoiceNumber,
        item.SupplierInvoiceNumber, item.ProjectId, item.SupplierId, item.PurchaseOrderId, item.PurchaseOrderVersionId,
        item.InvoiceDate, item.DueDate, item.Currency, item.SubtotalAmount, item.TaxAmount,
        item.PrintedGrossAmount, item.DeductionAmount, item.TotalAmount, item.AmountPaid,
        Snake(item.Status.ToString()), item.DisputeReason, item.HoldReason,
        item.ApprovalInstanceId,
        item.RowVersion, item.Lines.OrderBy(line => line.LineNo).Select(line => new SupplierInvoiceLineDetails(
            line.Id, line.LineNo, line.PurchaseOrderLineId, line.PurchaseOrderLineNo, line.Description,
            line.Quantity, line.UnitCode, line.UnitPrice, line.OriginalUnitCode, line.ConversionFactor,
            line.TaxRatePct, line.LineAmount, line.TaxAmount,
            Snake(line.MatchResult.ToString()), line.MatchableQuantity, line.QuantityVariance,
            line.PriceVariancePct, line.AmountVariance, line.AccruedAmountMatched)).ToArray(),
        Snake(item.DocumentType.ToString()), item.OriginalInvoiceId, item.TaxCode,
        item.WithholdingRatePct, item.WithholdingAmount, item.StampAmount,
        item.VarianceAcceptedBy, item.VarianceAcceptedAt, item.VarianceAcceptanceNote,
        item.DisputeResolutionNote, item.DisputeResolvedBy, item.DisputeResolvedAt);

    private static string Snake(string value) => string.Concat(value.Select((ch, i) => char.IsUpper(ch) && i > 0 ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));
    private static Result<T> TenantRequired<T>() => Result.Failure<T>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
    private static Result<T> DependencyMissing<T>(string message) => Result.Failure<T>(Error.Failure("procurement.external_dependency_unavailable", message));
    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation($"procurement.{code}", message));
    private static Result<T> NotFound<T>(string code, string message) => Result.Failure<T>(Error.NotFound($"procurement.{code}", message));
    private static Result<T> Conflict<T>(string code, string message) => Result.Failure<T>(Error.Conflict($"procurement.{code}", message));
}
