using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Procurement.Infrastructure.Application;

internal sealed class RfqService(
    ProcurementDbContext db,
    IProcurementPlatformGateway platform,
    ITenantContext tenantContext,
    IClock clock,
    IProcurementDocumentGateway? documents = null) : IRfqService
{
    private const string RfqNumberSeries = "PRC_RFQ";
    private const string QuoteNumberSeries = "PRC_QT";
    private const decimal FinancingRateMonthlyPct = 2m;

    public async Task<Result<RfqDetails>> CreateAsync(Guid actorId, CreateRfqRequest request, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty ||
            request.PurchaseRequestId == Guid.Empty || request.Lines is not { Count: > 0 } ||
            request.Invitations is not { Count: > 0 })
            return Fail<RfqDetails>("rfq_input_invalid", "Actor, project, purchase request, RFQ lines and invitations are required.");
        if (documents is null)
            return DependencyMissing<RfqDetails>("RFQ creation needs Platform's PRC_RFQ number series. No substitute number was generated.");

        var purchaseRequest = await db.PurchaseRequests.Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == request.PurchaseRequestId, ct).ConfigureAwait(false);
        if (purchaseRequest is null)
            return NotFound<RfqDetails>("purchase_request_not_found", "The source purchase request was not found in this tenant.");
        if (purchaseRequest.ProjectId != request.ProjectId ||
            purchaseRequest.Status is not (PurchaseRequestStatus.Approved or PurchaseRequestStatus.PartlyOrdered))
            return Conflict<RfqDetails>("purchase_request_not_orderable", "RFQ sourcing needs an approved request from the same project.");

        var sourceLines = purchaseRequest.Items.ToDictionary(item => item.Id);
        if (request.Lines.Any(line => line is null || line.PurchaseRequestLineId == Guid.Empty || line.Quantity <= 0m ||
                string.IsNullOrWhiteSpace(line.UnitCode)) ||
            request.Lines.Select(line => line.PurchaseRequestLineId).Distinct().Count() != request.Lines.Count)
            return Fail<RfqDetails>("rfq_lines_invalid", "RFQ lines must be valid and may reference each request line only once.");

        var rfqLines = new List<RfqLineInput>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            if (!sourceLines.TryGetValue(line.PurchaseRequestLineId, out var source))
                return Fail<RfqDetails>("rfq_request_line_not_found", "An RFQ line references a line outside the selected purchase request.");
            if (source.SourcingRoute != SourcingRoute.ManualRfq)
                return Fail<RfqDetails>("rfq_sourcing_route_mismatch", "Only manual-RFQ purchase-request lines can be sourced through an RFQ.");
            var remaining = source.RequestedQuantity.Amount - source.OrderedQuantity.Amount;
            if (source.WorkPackageId is not Guid workPackageId || source.CostCodeId is not Guid costCodeId ||
                line.Quantity > remaining ||
                !string.Equals(source.RequestedQuantity.Unit, line.UnitCode, StringComparison.OrdinalIgnoreCase))
                return Fail<RfqDetails>("rfq_request_line_mismatch", "RFQ quantity, unit and project coding must match an unfilled purchase-request line.");

            rfqLines.Add(new RfqLineInput(source.Id, workPackageId, costCodeId, source.MaterialId,
                source.Description, line.Quantity, source.RequestedQuantity.Unit));
        }

        var supplierIds = request.Invitations.Select(invitation => invitation.SupplierId).ToArray();
        if (supplierIds.Any(id => id == Guid.Empty) || supplierIds.Distinct().Count() != supplierIds.Length ||
            request.Invitations.Any(invitation => string.IsNullOrWhiteSpace(invitation.Channel)))
            return Fail<RfqDetails>("rfq_invitations_invalid", "Invitations require distinct suppliers and a channel.");
        var supplierProfiles = await db.SupplierProfiles.Where(profile => supplierIds.Contains(profile.PartyId))
            .ToDictionaryAsync(profile => profile.PartyId, ct).ConfigureAwait(false);
        if (supplierProfiles.Count != supplierIds.Length || supplierProfiles.Values.Any(profile =>
                profile.Status is SupplierProfileStatus.OnHold or SupplierProfileStatus.Blocked))
            return Fail<RfqDetails>("rfq_supplier_not_eligible", "Only known, non-blocked suppliers can be invited to an RFQ.");

        var rfqId = Guid.CreateVersion7();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var rfqNumber = await documents.AllocateDocumentNumberAsync(
                db.Database.GetDbConnection(), transaction.GetDbTransaction(), RfqNumberSeries, rfqId, ct).ConfigureAwait(false);
            var rfq = Rfq.Create(rfqId, tenantContext.Current, rfqNumber, request.ProjectId,
                request.Title, request.DeadlineAt, request.NeedByDate, request.Instructions,
                actorId, clock.UtcNow, rfqLines, request.PurchaseRequestId);
            await MarkPurchaseRequestItemsAsync(rfq, awaitingReview: false, ct).ConfigureAwait(false);
            foreach (var invitation in request.Invitations)
                rfq.AddInvitation(invitation.SupplierId, invitation.Channel);
            db.Rfqs.Add(rfq);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(rfq));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<RfqListPage>> ListAsync(Guid projectId, string? status, int page, int pageSize, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<RfqListPage>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 100)
            return Fail<RfqListPage>("rfq_list_filter_invalid", "Project and pagination values are invalid.");
        RfqStatus? parsed = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse(status, true, out RfqStatus value) || !Enum.IsDefined(value))
                return Fail<RfqListPage>("rfq_status_invalid", "The RFQ status filter is invalid.");
            parsed = value;
        }

        var query = db.Rfqs.AsNoTracking().Where(rfq => rfq.ProjectId == projectId);
        if (parsed.HasValue) query = query.Where(rfq => rfq.Status == parsed.Value);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var rows = await query.OrderByDescending(rfq => rfq.CreatedAt).ThenByDescending(rfq => rfq.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct).ConfigureAwait(false);
        var rowIds = rows.Select(rfq => rfq.Id).ToArray();
        var hydrated = rowIds.Length == 0 ? Array.Empty<Rfq>() : await Query().AsNoTracking()
            .Where(rfq => rowIds.Contains(rfq.Id)).ToArrayAsync(ct).ConfigureAwait(false);
        var byId = hydrated.ToDictionary(rfq => rfq.Id);
        var purchaseOrderIds = rowIds.Length == 0 ? new Dictionary<Guid, Guid>() : await db.PurchaseOrders.AsNoTracking()
            .Where(order => order.SourceRfqId.HasValue && rowIds.Contains(order.SourceRfqId.Value))
            .ToDictionaryAsync(order => order.SourceRfqId!.Value, order => order.Id, ct).ConfigureAwait(false);
        return Result.Success(new RfqListPage(rowIds.Select(id =>
            ToDetails(byId[id], purchaseOrderIds.TryGetValue(id, out var purchaseOrderId) ? purchaseOrderId : null))
            .ToArray(), page, pageSize, total));
    }

    public async Task<Result<RfqDetails>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (id == Guid.Empty) return Fail<RfqDetails>("rfq_id_invalid", "The RFQ id is invalid.");
        var rfq = await Query().AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
        var purchaseOrderId = await db.PurchaseOrders.AsNoTracking()
            .Where(order => order.SourceRfqId == id)
            .Select(order => (Guid?)order.Id)
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDetails(rfq, purchaseOrderId));
    }

    public Task<Result<RfqDetails>> AddInvitationAsync(Guid id, Guid actorId, CreateRfqInvitationRequest request, CancellationToken ct = default) =>
        MutateAsync(id, async rfq =>
        {
            if (actorId == Guid.Empty || request is null) throw new DomainRuleViolation("procurement.rfq_identity_invalid");
            var supplier = await db.SupplierProfiles.SingleOrDefaultAsync(profile => profile.PartyId == request.SupplierId, ct)
                .ConfigureAwait(false);
            if (supplier is null || supplier.Status is SupplierProfileStatus.OnHold or SupplierProfileStatus.Blocked)
                throw new DomainRuleViolation("procurement.rfq_supplier_not_eligible");
            rfq.AddInvitation(request.SupplierId, request.Channel);
        }, ct);

    public async Task<Result<RfqDetails>> SendAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (actorId == Guid.Empty) return Fail<RfqDetails>("rfq_identity_invalid", "An actor is required to send an RFQ.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var rfq = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
        var supplierIds = rfq.Invitations.Select(invitation => invitation.SupplierId).Distinct().ToArray();
        var profiles = await db.SupplierProfiles.Where(profile => supplierIds.Contains(profile.PartyId))
            .ToDictionaryAsync(profile => profile.PartyId, ct).ConfigureAwait(false);
        if (profiles.Count != supplierIds.Length || profiles.Values.Any(profile =>
                profile.Status is SupplierProfileStatus.OnHold or SupplierProfileStatus.Blocked))
            return Fail<RfqDetails>("rfq_supplier_not_eligible", "An invited supplier is missing, on hold or blocked; refresh the invitations before sending.");
        try
        {
            rfq.Send(actorId, clock.UtcNow);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(rfq));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<RfqDetails>> CaptureQuoteAsync(Guid id, Guid supplierId, Guid actorId, CaptureQuoteRequest request, bool mayCaptureLate, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (documents is null)
            return DependencyMissing<RfqDetails>("Quote registration needs Platform's PRC_QT number series. No substitute number was generated.");
        if (actorId == Guid.Empty || supplierId == Guid.Empty || request is null || request.Lines is not { Count: > 0 })
            return Fail<RfqDetails>("quote_input_invalid", "A quote actor and at least one quote line are required.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var rfq = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
        return await CaptureQuoteCoreAsync(rfq, supplierId, actorId, request, mayCaptureLate, null, transaction, ct).ConfigureAwait(false);
    }

    public async Task<Result<RfqDetails>> ReviseQuoteAsync(Guid id, Guid quoteId, Guid actorId, CaptureQuoteRequest request, bool mayCaptureLate, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (documents is null)
            return DependencyMissing<RfqDetails>("Quote revisions need Platform's PRC_QT number series. No substitute number was generated.");
        if (actorId == Guid.Empty || quoteId == Guid.Empty || request is null || request.Lines is not { Count: > 0 })
            return Fail<RfqDetails>("quote_revision_input_invalid", "Quote, actor and revised lines are required.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var rfq = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
        var previous = rfq.Quotes.SingleOrDefault(quote => quote.Id == quoteId && quote.IsCurrent);
        if (previous is null) return NotFound<RfqDetails>("quote_not_found", "The current quote was not found.");
        return await CaptureQuoteCoreAsync(rfq, previous.SupplierId, actorId, request, mayCaptureLate, previous, transaction, ct).ConfigureAwait(false);
    }

    public Task<Result<RfqDetails>> ExtendDeadlineAsync(Guid id, Guid actorId, ExtendRfqDeadlineRequest request, CancellationToken ct = default) =>
        MutateAsync(id, rfq => { rfq.ExtendDeadline(request?.DeadlineAt ?? default, actorId, clock.UtcNow); return Task.CompletedTask; }, ct);

    public Task<Result<RfqDetails>> CloseAsync(Guid id, Guid actorId, CancellationToken ct = default) =>
        MutateAsync(id, rfq => { rfq.Close(clock.UtcNow); return Task.CompletedTask; }, ct);

    public Task<Result<RfqDetails>> ReopenAsync(Guid id, Guid actorId, ReopenRfqRequest request, CancellationToken ct = default) =>
        MutateAsync(id, rfq => { rfq.Reopen(request?.DeadlineAt ?? default, actorId, clock.UtcNow); return Task.CompletedTask; }, ct);

    public async Task<Result<QuoteComparisonResult>> CompareAsync(Guid id, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return Result.Failure<QuoteComparisonResult>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        var rfq = await Query().AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<QuoteComparisonResult>("rfq_not_found", "The RFQ was not found.");
        try { return Result.Success(await BuildComparisonAsync(rfq, ct).ConfigureAwait(false)); }
        catch (DomainRuleViolation ex) { return Result.Failure<QuoteComparisonResult>(Error.Validation(ex.Code, ex.Message)); }
    }

    public async Task<Result<RfqDetails>> FreezeComparisonAsync(Guid id, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var rfq = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
        try
        {
            var comparison = await BuildComparisonAsync(rfq, ct).ConfigureAwait(false);
            rfq.FreezeComparison(comparison, clock.UtcNow);
            await MarkPurchaseRequestItemsAsync(rfq, awaitingReview: true, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(rfq));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public async Task<Result<RfqDetails>> AwardAsync(Guid id, Guid actorId, AwardRfqRequest request, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (id == Guid.Empty || actorId == Guid.Empty || request is null || request.QuoteId == Guid.Empty)
            return Fail<RfqDetails>("rfq_award_input_invalid", "RFQ, quote, actor and award reason are required.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var rfq = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
            if (rfq is null)
                return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
            if (await db.PurchaseOrders.AnyAsync(order => order.SourceRfqId == id, ct).ConfigureAwait(false))
                return Conflict<RfqDetails>("rfq_purchase_order_already_exists", "A purchase order already exists for this RFQ.");

            var quote = rfq.Quotes.SingleOrDefault(candidate => candidate.Id == request.QuoteId && candidate.IsCurrent);
            if (quote is null)
                return NotFound<RfqDetails>("quote_not_found", "The current quote was not found.");

            var orderDate = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
            var rfqLines = rfq.Lines.ToDictionary(line => line.Id);
            if (quote.Lines.Count != rfq.Lines.Count || quote.Lines.Any(line => !rfqLines.ContainsKey(line.RfqLineId)))
                return Conflict<RfqDetails>("rfq_award_quote_incomplete", "The selected quote must cover every RFQ line before it can create a purchase order.");
            var overOrder = await ValidateAwardQuantitiesAsync(rfq, quote, rfqLines, ct).ConfigureAwait(false);
            if (overOrder is not null)
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                return Result.Failure<RfqDetails>(overOrder);
            }

            rfq.Award(actorId, request.QuoteId, request.Reason, request.OverrideReason, clock.UtcNow);
            await LinkPurchaseRequestItemsToOrderDraftAsync(rfq, ct).ConfigureAwait(false);

            var poId = Guid.CreateVersion7();
            var poNumber = await platform.AllocateDocumentNumberAsync(
                db.Database.GetDbConnection(), transaction.GetDbTransaction(),
                ProcurementApprovalRecordTypes.PurchaseOrderSeries,
                ProcurementApprovalRecordTypes.PurchaseOrder, poId, ct).ConfigureAwait(false);
            var poLines = quote.Lines.OrderBy(line => rfqLines[line.RfqLineId].PurchaseRequestLineId).Select(line =>
            {
                var source = rfqLines[line.RfqLineId];
                var plannedDate = orderDate.AddDays(line.LeadTimeDays);
                var netUnitPrice = quote.VatIncluded && line.VatRatePct > 0m
                    ? Math.Round(line.UnitPrice / (1m + line.VatRatePct / 100m), 4, MidpointRounding.AwayFromZero)
                    : line.UnitPrice;
                return new PurchaseOrderLineInput(
                    source.PurchaseRequestLineId,
                    line.Id,
                    source.MaterialId,
                    source.Description,
                    line.Quantity,
                    source.UnitCode,
                    netUnitPrice,
                    line.DiscountPct,
                    line.VatRatePct,
                    source.WorkPackageId,
                    source.CostCodeId,
                    rfq.NeedByDate ?? plannedDate,
                    [new PurchaseOrderDeliverySlotInput(plannedDate, line.Quantity)],
                    ReceiptRequired: true,
                    LeadTimeDays: line.LeadTimeDays);
            }).ToArray();
            var version = new PurchaseOrderVersionInput(
                orderDate,
                quote.Currency,
                quote.FxRate,
                quote.DiscountAmount,
                quote.TransportAmount,
                0m,
                poLines,
                PaymentTermsCode: null,
                CreditDays: quote.CreditDays,
                OtherChargesAmount: quote.OtherChargesAmount);
            var order = PurchaseOrder.Create(
                poId, tenantContext.Current, poNumber, rfq.ProjectId, quote.SupplierId,
                PurchaseOrderOrigin.RfqAward, null, rfq.Id, quote.Id, version, actorId, clock.UtcNow);

            db.PurchaseOrders.Add(order);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            var details = ToDetails(rfq, order.Id);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Conflict<RfqDetails>("rfq_purchase_order_already_exists", "A purchase order already exists for this RFQ.");
        }
    }

    public Task<Result<RfqDetails>> CancelAsync(Guid id, string reason, CancellationToken ct = default) =>
        MutateAsync(id, rfq => { rfq.Cancel(reason ?? string.Empty, clock.UtcNow); return Task.CompletedTask; }, ct);

    private async Task<Result<RfqDetails>> CaptureQuoteCoreAsync(Rfq rfq, Guid supplierId, Guid actorId,
        CaptureQuoteRequest request, bool mayCaptureLate, Quote? previous, IDbContextTransaction transaction, CancellationToken ct)
    {
        try
        {
            var profile = await db.SupplierProfiles.AsNoTracking().SingleOrDefaultAsync(item => item.PartyId == supplierId, ct).ConfigureAwait(false);
            if (profile is null || profile.Status is SupplierProfileStatus.Blocked or SupplierProfileStatus.OnHold)
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                return Fail<RfqDetails>("rfq_supplier_not_eligible", "The supplier is missing, blocked or on hold.");
            }
            var quoteId = Guid.CreateVersion7();
            var number = await documents!.AllocateDocumentNumberAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(), QuoteNumberSeries, quoteId, ct).ConfigureAwait(false);
            if (!Enum.TryParse<QuoteChannel>(ToPascalCase(request.Channel), true, out var channel))
                throw new DomainRuleViolation("procurement.quote_channel_invalid", "Quote channel is invalid.");
            var lines = request.Lines.Select(line =>
            {
                if (!Enum.TryParse<QuoteSpecMatch>(ToPascalCase(line.SpecMatch), true, out var specMatch))
                    throw new DomainRuleViolation("procurement.quote_spec_match_invalid", "Quote specification match value is invalid.");
                return new QuoteLineInput(line.RfqLineId, line.Quantity,
                    line.UnitPrice, line.DiscountPct, line.VatRatePct, specMatch, line.LeadTimeDays);
            }).ToArray();
            var quote = Quote.Capture(quoteId, tenantContext.Current, number, rfq.Id, supplierId,
                request.SupplierQuoteReference, channel, request.Currency, request.FxRate,
                request.ReceivedOn, request.ValidUntil, request.CreditDays, request.AdvancePct,
                request.TransportAmount, request.OtherChargesAmount, request.DiscountAmount,
                request.MinimumOrderAmount, request.VatIncluded, request.Detail, request.FileId,
                lines,
                previous is null ? 1 : previous.RevisionNo + 1,
                previous?.Id);
            if (previous is null) rfq.AddQuote(quote, clock.UtcNow, mayCaptureLate);
            else rfq.AddQuoteRevision(quote, previous.Id, clock.UtcNow, mayCaptureLate);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(rfq));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.Validation(ex.Code, ex.Message));
        }
    }

    private async Task<Result<RfqDetails>> MutateAsync(Guid id, Func<Rfq, Task> change, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant) return Result.Failure<RfqDetails>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (id == Guid.Empty) return Fail<RfqDetails>("rfq_id_invalid", "The RFQ id is invalid.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var rfq = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, ct).ConfigureAwait(false);
        if (rfq is null) return NotFound<RfqDetails>("rfq_not_found", "The RFQ was not found.");
        try
        {
            await change(rfq).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDetails(rfq));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<RfqDetails>(Error.PreconditionFailed("concurrency.precondition_failed", "The RFQ has changed."));
        }
    }

    private async Task<QuoteComparisonResult> BuildComparisonAsync(Rfq rfq, CancellationToken ct)
    {
        var supplierIds = rfq.Quotes.Where(quote => quote.IsCurrent).Select(quote => quote.SupplierId).Distinct().ToArray();
        var profiles = await db.SupplierProfiles.AsNoTracking().Where(profile => supplierIds.Contains(profile.PartyId))
            .ToDictionaryAsync(profile => profile.PartyId, ct).ConfigureAwait(false);
        var facts = supplierIds.ToDictionary(id => id, id =>
        {
            var profile = profiles.GetValueOrDefault(id);
            return new SupplierComparisonFacts(
                profile is null || profile.Status is SupplierProfileStatus.Blocked or SupplierProfileStatus.OnHold,
                QuoteComparisonCalculator.DefaultReliabilityScore);
        });

        var recentPrices = new Dictionary<Guid, decimal>();
        if (rfq.Lines.Any(line => line.MaterialId.HasValue))
        {
            var issuedOrders = await db.PurchaseOrders.AsNoTracking()
                .Where(order => order.Status == PurchaseOrderStatus.Issued)
                .Include(order => order.Versions).ThenInclude(version => version.Lines)
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var rfqLine in rfq.Lines.Where(line => line.MaterialId.HasValue))
            {
                var latest = issuedOrders
                    .OrderByDescending(order => order.IssuedAt)
                    .SelectMany(order => order.Versions.Where(version => version.VersionNo == order.CurrentVersionNo)
                        .SelectMany(version => version.Lines.Where(line => line.MaterialId == rfqLine.MaterialId)
                            .Select(line => new { Order = order, Version = version, Line = line })))
                    .FirstOrDefault();
                if (latest is not null)
                    recentPrices[rfqLine.Id] = Math.Round(latest.Line.UnitPrice *
                        (1m - latest.Line.DiscountPct / 100m) * latest.Version.FxRate, 4, MidpointRounding.AwayFromZero);
            }
        }

        return QuoteComparisonCalculator.Compute(rfq, rfq.Quotes, facts, FinancingRateMonthlyPct,
            new QuoteComparisonWeights(), DateOnly.FromDateTime(clock.UtcNow.UtcDateTime),
            recentUnitPriceByRfqLineId: recentPrices);
    }

    private async Task MarkPurchaseRequestItemsAsync(Rfq rfq, bool awaitingReview, CancellationToken ct)
    {
        if (!awaitingReview)
            return;

        var lineIds = rfq.Lines.Select(line => line.PurchaseRequestLineId).Distinct().ToArray();
        if (lineIds.Length == 0)
            return;

        var requests = await db.PurchaseRequests
            .Include(request => request.Items)
            .Where(request => request.Items.Any(item => lineIds.Contains(item.Id)))
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var request in requests)
        {
            foreach (var item in request.Items.Where(item => lineIds.Contains(item.Id)).ToArray())
            {
                if (item.Status == PurchaseRequestItemStatus.InSourcing)
                    request.MarkItemAwaitingReview(item.Id);
            }
        }
    }

    private async Task LinkPurchaseRequestItemsToOrderDraftAsync(Rfq rfq, CancellationToken ct)
    {
        var lineIds = rfq.Lines.Select(line => line.PurchaseRequestLineId).Distinct().ToArray();
        if (lineIds.Length == 0)
            return;

        var requests = await db.PurchaseRequests
            .Include(request => request.Items)
            .Where(request => request.Items.Any(item => lineIds.Contains(item.Id)))
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var request in requests)
        {
            foreach (var item in request.Items.Where(item => lineIds.Contains(item.Id)).ToArray())
                request.CreateItemPurchaseOrderDraft(item.Id);
        }
    }

    private async Task<Error?> ValidateAwardQuantitiesAsync(
        Rfq rfq,
        Quote quote,
        Dictionary<Guid, RfqLine> rfqLines,
        CancellationToken ct)
    {
        var quoteLines = quote.Lines.GroupBy(line => line.RfqLineId).ToDictionary(group => group.Key, group => group.First());
        var requestLineIds = rfq.Lines.Select(line => line.PurchaseRequestLineId).Distinct().ToArray();
        var requestLines = await db.PurchaseRequestLines
            .AsNoTracking()
            .Where(item => requestLineIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, ct).ConfigureAwait(false);
        var committed = await PurchaseRequestCommitments.GetCommittedQuantitiesAsync(
            db, requestLineIds, excludePurchaseOrderId: null, ct).ConfigureAwait(false);

        foreach (var rfqLine in rfq.Lines)
        {
            if (!quoteLines.TryGetValue(rfqLine.Id, out var quoteLine) ||
                quoteLine.Quantity <= 0m || quoteLine.Quantity > rfqLines[rfqLine.Id].Quantity)
            {
                return Error.Validation(
                    "procurement.rfq_award_exceeds_request",
                    "The awarded quote quantity cannot exceed its RFQ line quantity.");
            }

            if (!requestLines.TryGetValue(rfqLine.PurchaseRequestLineId, out var source))
            {
                return Error.Conflict(
                    "procurement.purchase_request_not_found",
                    "The request line behind the awarded RFQ was not found in this tenant.");
            }

            if (source.SourcingRoute != SourcingRoute.ManualRfq)
            {
                return Error.Conflict(
                    "procurement.rfq_sourcing_route_mismatch",
                    "Only manual-RFQ purchase-request lines can be awarded through an RFQ.");
            }

            var used = Math.Max(committed.GetValueOrDefault(source.Id), source.OrderedQuantity.Amount);
            if (quoteLine.Quantity > source.RequestedQuantity.Amount - used)
            {
                return Error.Validation(
                    "procurement.rfq_award_exceeds_request",
                    "The awarded quote, together with other open purchase orders, would order more than the requested request quantity.");
            }
        }

        return null;
    }

    private IQueryable<Rfq> Query() => db.Rfqs
        .Include(rfq => rfq.Lines)
        .Include(rfq => rfq.Invitations)
        .Include(rfq => rfq.Quotes).ThenInclude(quote => quote.Lines)
        .Include(rfq => rfq.ComparisonSnapshot).ThenInclude(snapshot => snapshot!.Lines);

    private static RfqDetails ToDetails(Rfq rfq, Guid? purchaseOrderId = null) => new(
        rfq.Id, rfq.RfqNumber, rfq.ProjectId, rfq.Title, Snake(rfq.Status.ToString()), rfq.DeadlineAt,
        rfq.NeedByDate, rfq.Instructions, rfq.SentAt, rfq.ClosedAt, rfq.AwardedAt, rfq.AwardedBy,
        rfq.AwardReason, rfq.AwardOverrideReason, rfq.RowVersion,
        rfq.Lines.OrderBy(line => line.Id).Select(line => new RfqLineDetails(line.Id, line.PurchaseRequestLineId,
            line.WorkPackageId, line.CostCodeId, line.MaterialId, line.Description, line.Quantity, line.UnitCode)).ToArray(),
        rfq.Invitations.OrderBy(invitation => invitation.SupplierId).Select(invitation => new RfqInvitationDetails(
            invitation.SupplierId, invitation.Channel, Snake(invitation.Status.ToString()), invitation.ViewedAt, invitation.RespondedAt)).ToArray(),
        rfq.Quotes.OrderBy(quote => quote.SupplierId).ThenBy(quote => quote.RevisionNo).Select(quote => new QuoteDetails(
            quote.Id, quote.SupplierId, quote.QuoteNumber, quote.SupplierQuoteReference, quote.RevisionNo,
            quote.SupersedesId, quote.IsCurrent, Snake(quote.Status.ToString()), Snake(quote.Channel.ToString()),
            quote.Currency, quote.FxRate, quote.ReceivedOn, quote.ValidUntil, quote.CreditDays, quote.AdvancePct, quote.IsLate,
            quote.Lines.OrderBy(line => line.RfqLineId).Select(line => new QuoteLineDetails(line.Id, line.RfqLineId,
                line.Quantity, line.UnitPrice, line.DiscountPct, line.VatRatePct, Snake(line.SpecMatch.ToString()), line.LeadTimeDays)).ToArray())).ToArray(),
        rfq.ComparisonSnapshot?.Lines.OrderBy(line => line.RowNo).Select(line => new QuoteComparisonSnapshotLineDetails(
            line.QuoteId, line.RowNo, line.LandedAmount, line.CreditValueAmount, line.AdvanceCostAmount,
            line.EffectiveAmount, line.LeadTimeDays, line.ReliabilityScore, line.CostScore, line.LeadTimeScore,
            line.TotalScore, line.Rank, line.ExclusionReason, line.PriceAboveRecent)).ToArray() ?? [],
        purchaseOrderId,
        rfq.SourcePurchaseRequestId,
        BuildActivity(rfq));

    private static RfqActivity[] BuildActivity(Rfq rfq)
    {
        var entries = new List<RfqActivity>();
        entries.Add(new RfqActivity(Guid.CreateVersion7(), "created", new DateTimeOffset(rfq.CreatedAt, TimeSpan.Zero), rfq.CreatedBy, null));
        if (rfq.SentAt.HasValue)
            entries.Add(new RfqActivity(Guid.CreateVersion7(), "sent", rfq.SentAt.Value, rfq.SentBy, null));
        if (rfq.ClosedAt.HasValue)
        {
            if (rfq.Status == RfqStatus.Cancelled)
                entries.Add(new RfqActivity(Guid.CreateVersion7(), "cancelled", rfq.ClosedAt.Value, null, rfq.CancelReason));
            else
                entries.Add(new RfqActivity(Guid.CreateVersion7(), "closed", rfq.ClosedAt.Value, null, null));
        }
        if (rfq.AwardedAt.HasValue)
        {
            var note = rfq.AwardReason;
            if (!string.IsNullOrWhiteSpace(rfq.AwardOverrideReason))
                note = string.IsNullOrWhiteSpace(note) ? rfq.AwardOverrideReason : note + " (override: " + rfq.AwardOverrideReason + ")";
            entries.Add(new RfqActivity(Guid.CreateVersion7(), "awarded", rfq.AwardedAt.Value, rfq.AwardedBy, note));
        }
        return entries.OrderBy(entry => entry.At).ToArray();
    }

    private static string Snake(string value) => string.Concat(value.Select((ch, index) =>
        char.IsUpper(ch) && index > 0 ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));

    private static string ToPascalCase(string? value) => string.IsNullOrWhiteSpace(value) ? string.Empty :
        string.Concat(value.Trim().Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));

    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation($"procurement.{code}", message));
    private static Result<T> NotFound<T>(string code, string message) => Result.Failure<T>(Error.NotFound($"procurement.{code}", message));
    private static Result<T> Conflict<T>(string code, string message) => Result.Failure<T>(Error.Conflict($"procurement.{code}", message));
    private static Result<T> DependencyMissing<T>(string message) => Result.Failure<T>(Error.Failure("procurement.external_dependency_unavailable", message));
}
