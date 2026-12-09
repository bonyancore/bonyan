using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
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
        var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
            .AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.PurchaseOrderId, ct).ConfigureAwait(false);
        if (order is null) return NotFound<SupplierInvoiceDetails>("purchase_order_not_found", "The purchase order was not found.");
        var version = order.Versions.SingleOrDefault(item => item.VersionNo == order.CurrentVersionNo);
        if (order.Status != PurchaseOrderStatus.Issued || version?.Status != PurchaseOrderVersionStatus.Issued)
            return Conflict<SupplierInvoiceDetails>("purchase_order_not_issued", "An invoice can only be registered against an issued purchase order.");
        if (request.ProjectId != order.ProjectId)
            return Fail<SupplierInvoiceDetails>("purchase_order_project_mismatch", "The purchase order belongs to a different project.");
        if (request.Lines is null || request.Lines.Count == 0 || request.Lines.Any(line =>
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

        var dueDateBase = request.InvoiceDate;
        if (version.PaymentTermsCode?.EndsWith("_receipt", StringComparison.OrdinalIgnoreCase) == true)
        {
            var lastReceiptDate = await db.GoodsReceipts.Where(item => item.PurchaseOrderId == order.Id && item.Status == GoodsReceiptStatus.Posted)
                .MaxAsync(item => (DateOnly?)item.ReceiptDate, ct).ConfigureAwait(false);
            if (!lastReceiptDate.HasValue)
                return Conflict<SupplierInvoiceDetails>("invoice_receipt_terms_without_receipt", "The PO payment terms start when goods are received, but no posted receipt exists yet.");
            dueDateBase = lastReceiptDate.Value;
        }
        var dueDate = dueDateBase.AddDays(version.CreditDays);
        try
        {
            var invoice = SupplierInvoice.CreateDraft(Guid.CreateVersion7(), tenantContext.Current, order.ProjectId,
                order.SupplierId, order.Id, version.Id, request.SupplierInvoiceNumber, request.InvoiceDate,
                dueDate, request.Currency, request.DeductionAmount, request.Comment, actorId,
                DateTimeOffset.UtcNow, normalizedLines);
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
        try
        {
            if (!await LockPurchaseOrderAsync(invoice.PurchaseOrderId, ct).ConfigureAwait(false))
                return NotFound<SupplierInvoiceDetails>("purchase_order_not_found", "The invoice's purchase order was not found.");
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
                    item.Status != SupplierInvoiceStatus.Cancelled && item.Status != SupplierInvoiceStatus.Reversed)
                .SelectMany(item => item.Lines).Where(line => lineIds.Contains(line.PurchaseOrderLineId))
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
                    0m, 0m, 0m, 0m)));
            }
            var number = documents is null
                ? null
                : await documents.AllocateDocumentNumberAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(), "PRC_SI", invoice.Id, ct).ConfigureAwait(false);
            invoice.Match(number, version.Id, matches, actorId, clock.UtcNow);
            var events = invoice.DrainIntegrationEvents();
            // One SaveChanges commits the invoice and its outbox rows together.
            Publish(events, invoice.ProjectId, actorId);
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
            Publish(events, invoice.ProjectId, actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        { await transaction.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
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
            invoice.SubmitForApproval(approval.Value, actorId, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        { await transaction.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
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
            Publish(events, invoice.ProjectId, actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(invoice));
        }
        catch (DomainRuleViolation ex)
        { await transaction.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<SupplierInvoiceDetails>(Error.Validation(ex.Code, ex.Message)); }
    }

    /// <summary>
    /// Enqueues the invoice's events in the Procurement context and its open transaction, so the
    /// invoice and its events are committed by the same SaveChanges.
    /// </summary>
    private void Publish(IReadOnlyList<object> events, Guid projectId, Guid actorId)
    {
        if (events.Count == 0) return;
        var outbox = new EfOutboxWriter(db, tenantContext, clock);
        foreach (var evt in events)
        {
            switch (evt)
            {
                case SupplierInvoiceRegisteredV1 registered: outbox.Publish(registered, projectId, actorId); break;
                case SupplierInvoiceMatchedV1 matched: outbox.Publish(matched, projectId, actorId); break;
                case SupplierInvoiceDisputedV1 disputed: outbox.Publish(disputed, projectId, actorId); break;
                case SupplierInvoicePostedV1 posted: outbox.Publish(posted, projectId, actorId); break;
                default: throw new InvalidOperationException(
                    $"Supplier invoice '{projectId}' produced an unknown integration event '{evt.GetType().Name}'.");
            }
        }
    }

    /// <summary>
    /// Takes the row lock on the purchase order for the rest of this transaction. The lock is read
    /// with <see cref="RelationalDatabaseFacadeExtensions.SqlQuery{TResult}"/> because an entity query
    /// maps the table's <c>xmin</c> system column, which <c>SELECT *</c> does not return.
    /// </summary>
    private async Task<bool> LockPurchaseOrderAsync(Guid purchaseOrderId, CancellationToken ct)
    {
        var tenantId = tenantContext.Current.Value;
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.purchase_orders WHERE tenant_id = {tenantId} AND id = {purchaseOrderId} FOR UPDATE")
            .ToListAsync(ct).ConfigureAwait(false);
        return locked.Count > 0;
    }

    private static SupplierInvoiceDetails ToDetails(SupplierInvoice item) => new(item.Id, item.InvoiceNumber,
        item.SupplierInvoiceNumber, item.ProjectId, item.SupplierId, item.PurchaseOrderId, item.PurchaseOrderVersionId,
        item.InvoiceDate, item.DueDate, item.Currency, item.SubtotalAmount, item.TaxAmount,
        item.DeductionAmount, item.TotalAmount, item.AmountPaid, Snake(item.Status.ToString()), item.DisputeReason,
        item.RowVersion, item.Lines.OrderBy(line => line.LineNo).Select(line => new SupplierInvoiceLineDetails(
            line.Id, line.LineNo, line.PurchaseOrderLineId, line.PurchaseOrderLineNo, line.Description,
            line.Quantity, line.UnitCode, line.UnitPrice, line.OriginalUnitCode, line.ConversionFactor,
            line.TaxRatePct, line.LineAmount, line.TaxAmount,
            Snake(line.MatchResult.ToString()), line.MatchableQuantity, line.QuantityVariance,
            line.PriceVariancePct, line.AmountVariance, line.AccruedAmountMatched)).ToArray());

    private static string Snake(string value) => string.Concat(value.Select((ch, i) => char.IsUpper(ch) && i > 0 ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));
    private static Result<T> TenantRequired<T>() => Result.Failure<T>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
    private static Result<T> DependencyMissing<T>(string message) => Result.Failure<T>(Error.Failure("procurement.external_dependency_unavailable", message));
    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation($"procurement.{code}", message));
    private static Result<T> NotFound<T>(string code, string message) => Result.Failure<T>(Error.NotFound($"procurement.{code}", message));
    private static Result<T> Conflict<T>(string code, string message) => Result.Failure<T>(Error.Conflict($"procurement.{code}", message));
}
