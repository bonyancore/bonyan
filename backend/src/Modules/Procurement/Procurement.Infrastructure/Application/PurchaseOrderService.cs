using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Procurement.Infrastructure.Application;

/// <summary>
/// PRC-408 purchase-order workflow. Every command opens one transaction, writes the aggregate, drains
/// its integration events into <c>platform.outbox</c> through <see cref="EfOutboxWriter"/> and commits
/// once, so a consumer never sees a state change without its event.
/// </summary>
internal sealed class PurchaseOrderService(
    ProcurementDbContext db,
    IProcurementPlatformGateway platform,
    ICostPeriodGuard periods,
    ITenantContext tenantContext,
    IClock clock) : IPurchaseOrderService
{
    private const int MaximumLines = 200;

    public async Task<Result<PurchaseOrderDetails>> CreateAsync(
        Guid actorId,
        CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateVersion(request?.Version);
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty ||
            request.SupplierId == Guid.Empty)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(
                "procurement.purchase_order_input_invalid",
                "A valid actor, project, supplier and version are required."));
        }

        if (validation is not null)
        {
            return Result.Failure<PurchaseOrderDetails>(validation);
        }

        if (!Enum.TryParse<PurchaseOrderOrigin>(ToPascalCase(request.Origin), out var origin))
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(
                "procurement.purchase_order_origin_invalid",
                "Origin must be manual, purchase_request or rfq_award."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var tenant = tenantContext.Current;
        var purchaseOrderId = Guid.CreateVersion7();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var sourceError = await ValidateOrderOriginAsync(request, origin, cancellationToken)
                .ConfigureAwait(false);
            if (sourceError is not null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(sourceError);
            }

            var mismatch = await CheckWorkPackagesAsync(request.ProjectId, request.Version.Lines, cancellationToken)
                .ConfigureAwait(false);
            if (mismatch is not null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(mismatch);
            }

            var number = await platform.AllocateDocumentNumberAsync(
                db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                ProcurementApprovalRecordTypes.PurchaseOrderSeries,
                ProcurementApprovalRecordTypes.PurchaseOrder,
                purchaseOrderId,
                cancellationToken)
                .ConfigureAwait(false);

            var order = PurchaseOrder.Create(
                purchaseOrderId,
                tenant,
                number,
                request.ProjectId,
                request.SupplierId,
                origin,
                request.SourcePurchaseRequestId,
                request.SourceRfqId,
                request.SourceQuoteId,
                ToVersionInput(request.Version),
                actorId,
                clock.UtcNow);

            db.PurchaseOrders.Add(order);
            await LinkPurchaseRequestDraftAsync(order, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(order);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    public async Task<Result<PurchaseOrderDetails>> GetAsync(
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default)
    {
        if (purchaseOrderId == Guid.Empty || !tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseOrderDetails>(purchaseOrderId == Guid.Empty
                ? Error.Validation("procurement.purchase_order_id_invalid", "The purchase order id is invalid.")
                : Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        }

        var order = await QueryWithVersions()
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == purchaseOrderId, cancellationToken)
            .ConfigureAwait(false);

        return order is null
            ? Result.Failure<PurchaseOrderDetails>(NotFound())
            : Result.Success(ToDetails(order));
    }

    public async Task<Result<PurchaseOrderListPage>> ListAsync(
        Guid projectId, Guid? supplierId, string? status, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<PurchaseOrderListPage>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 200)
            return Result.Failure<PurchaseOrderListPage>(Error.Validation("procurement.purchase_order_list_filter_invalid", "Project and pagination values are invalid."));
        PurchaseOrderStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse(status, true, out PurchaseOrderStatus parsed) || !Enum.IsDefined(parsed))
                return Result.Failure<PurchaseOrderListPage>(Error.Validation("procurement.purchase_order_status_invalid", "The purchase-order status filter is invalid."));
            parsedStatus = parsed;
        }

        var query = db.PurchaseOrders.AsNoTracking().Where(order => order.ProjectId == projectId);
        if (supplierId.HasValue) query = query.Where(order => order.SupplierId == supplierId.Value);
        if (parsedStatus.HasValue) query = query.Where(order => order.Status == parsedStatus.Value);
        var totalCount = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.OrderByDescending(order => order.CreatedAt).ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(order => order.Id)
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var orders = ids.Length == 0 ? new List<PurchaseOrder>() : await QueryWithVersions().AsNoTracking()
            .Where(order => ids.Contains(order.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = orders.ToDictionary(order => order.Id);
        return Result.Success(new PurchaseOrderListPage(ids.Select(id => ToDetails(byId[id])).ToArray(), page, pageSize, totalCount));
    }

    public async Task<Result<PurchaseOrderDetails>> ReplaceDraftAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        PurchaseOrderVersionRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateVersion(request);
        if (validation is not null)
        {
            return Result.Failure<PurchaseOrderDetails>(validation);
        }

        var version = ToVersionInput(request);
        return await MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            async order =>
            {
                await EnsureVersionWithinRequestAsync(order, version, cancellationToken).ConfigureAwait(false);
                order.ReplaceDraftVersion(version, actorId, clock.UtcNow);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PurchaseOrderDetails>> SubmitAsync(
        Guid actorId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || purchaseOrderId == Guid.Empty)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(
                "procurement.purchase_order_identity_invalid",
                "A valid actor and purchase order id are required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var order = await QueryWithVersions()
                .SingleOrDefaultAsync(candidate => candidate.Id == purchaseOrderId, cancellationToken)
                .ConfigureAwait(false);
            if (order is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(NotFound());
            }

            var version = order.PendingVersion ?? order.CurrentVersion;
            var amount = version.BaseTotalAmount;
            if (amount <= 0m)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(Error.Validation(
                    "procurement.po_amount_invalid",
                    "A purchase order needs a positive base amount before it can be submitted."));
            }

            var approval = await platform.RequestDocumentApprovalAsync(
                db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                ProcurementApprovalRecordTypes.PurchaseOrder,
                actorId,
                order.Id,
                order.ProjectId,
                amount,
                version.Currency,
                cancellationToken).ConfigureAwait(false);

            if (approval.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(approval.Error);
            }

            // The budget check of Notion 06 §3 is served by Cost's IBudgetCheck contract, which is not
            // implemented yet; the aggregate must therefore treat the check as not run rather than
            // assume the order is within budget.
            order.SubmitForApproval(
                approval.Value, actorId, ProcurementBudgetDecision.NotChecked, null, clock.UtcNow);
            await PublishEventsAsync(order, actorId, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(order);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(exception.Code, exception.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseOrderDetails>(PreconditionFailed());
        }
    }

    public async Task<Result<PurchaseOrderDetails>> IssueAsync(
        Guid actorId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || purchaseOrderId == Guid.Empty)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(
                "procurement.purchase_order_identity_invalid",
                "A valid actor and purchase order id are required."));
        }

        return await MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion: null,
            async order =>
            {
                var supplierStatus = await db.SupplierProfiles
                    .AsNoTracking()
                    .Where(profile => profile.PartyId == order.SupplierId)
                    .Select(profile => (SupplierProfileStatus?)profile.Status)
                    .SingleOrDefaultAsync(cancellationToken)
                    .ConfigureAwait(false);
                var supplierEligible = supplierStatus == SupplierProfileStatus.Approved;

                var periodOpen = await periods
                    .IsOpenAsync(order.ProjectId, order.CurrentVersion.OrderDate, cancellationToken)
                    .ConfigureAwait(false);

                order.Issue(actorId, supplierEligible, periodOpen, clock.UtcNow);
                await RecordPurchaseRequestOrdersAsync(order, cancellationToken).ConfigureAwait(false);
                await new PurchaseOrderBalanceUpdater(db).SyncOrderedAsync(order, clock.UtcNow, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<PurchaseOrderDetails>> CreateAmendmentAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        CreatePurchaseOrderAmendmentRequest request,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            order =>
            {
                order.CreateAmendment(request?.ChangeReason ?? string.Empty, actorId, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

    public async Task<Result<PurchaseOrderDetails>> ReplaceAmendmentAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        PurchaseOrderVersionRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateVersion(request);
        if (validation is not null)
        {
            return Result.Failure<PurchaseOrderDetails>(validation);
        }

        var version = ToVersionInput(request);
        return await MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            async order =>
            {
                await EnsureVersionWithinRequestAsync(order, version, cancellationToken).ConfigureAwait(false);
                order.ReplaceAmendment(version, actorId, clock.UtcNow);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<PurchaseOrderDetails>> CancelAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        CancelPurchaseOrderRequest request,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            async order =>
            {
                var hasReceipts = await db.GoodsReceipts.AnyAsync(
                    receipt => receipt.PurchaseOrderId == order.Id && receipt.Status == GoodsReceiptStatus.Posted,
                    cancellationToken).ConfigureAwait(false);
                var hasInvoices = await db.SupplierInvoices.AnyAsync(
                    invoice => invoice.PurchaseOrderId == order.Id &&
                               invoice.Status != SupplierInvoiceStatus.Cancelled &&
                               invoice.Status != SupplierInvoiceStatus.Reversed,
                    cancellationToken).ConfigureAwait(false);
                order.Cancel(request?.Reason ?? string.Empty, hasReceipts, hasInvoices, actorId, clock.UtcNow);
            },
            cancellationToken);

    public async Task ApplyApprovalOutcomeAsync(
        Guid purchaseOrderId,
        Guid approvalInstanceId,
        bool approved,
        Guid actorId,
        string? comment,
        CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The purchase-order approval outcome needs the consumer's open transaction.");
        }

        var order = await QueryWithVersions()
            .SingleOrDefaultAsync(candidate => candidate.Id == purchaseOrderId, cancellationToken)
            .ConfigureAwait(false);

        if (order is null)
        {
            throw new InvalidOperationException(
                $"Approval '{approvalInstanceId}' refers to missing purchase order '{purchaseOrderId}'.");
        }

        order.ApplyApprovalOutcome(approvalInstanceId, approved, actorId, comment, clock.UtcNow);
        if (approved)
        {
            await RecordPurchaseRequestOrdersAsync(order, cancellationToken).ConfigureAwait(false);
            await new PurchaseOrderBalanceUpdater(db).SyncOrderedAsync(order, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await PublishEventsAsync(order, actorId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<PurchaseOrderDetails>> MutateAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        Func<PurchaseOrder, Task> change,
        CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty || purchaseOrderId == Guid.Empty)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(
                "procurement.purchase_order_identity_invalid",
                "A valid actor and purchase order id are required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseOrderDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var order = await QueryWithVersions()
                .SingleOrDefaultAsync(candidate => candidate.Id == purchaseOrderId, cancellationToken)
                .ConfigureAwait(false);
            if (order is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(NotFound());
            }

            if (expectedVersion is { } expected && expected != order.RowVersion)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseOrderDetails>(PreconditionFailed());
            }

            await change(order).ConfigureAwait(false);
            await PublishEventsAsync(order, actorId, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(order);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseOrderDetails>(Error.Validation(exception.Code, exception.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseOrderDetails>(PreconditionFailed());
        }
    }

    public Task<Result<PurchaseOrderDetails>> AcknowledgeAsync(
        Guid actorId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion: null,
            order =>
            {
                order.Acknowledge(actorId, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

    public Task<Result<PurchaseOrderDetails>> ShortCloseAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        ShortClosePurchaseOrderRequest request,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            order =>
            {
                order.ShortClose(request?.Reason ?? string.Empty, actorId, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

    private async Task LinkPurchaseRequestDraftAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        if (order.SourcePurchaseRequestId is not { } requestId)
            return;

        var request = await db.PurchaseRequests
            .Include(item => item.Items)
            .SingleOrDefaultAsync(candidate => candidate.Id == requestId, cancellationToken)
            .ConfigureAwait(false);
        if (request is null)
            return;

        var lineIds = order.CurrentVersion.Lines
            .Where(line => line.PurchaseRequestLineId.HasValue)
            .Select(line => line.PurchaseRequestLineId!.Value)
            .Distinct()
            .ToArray();
        foreach (var itemId in lineIds)
        {
            if (request.Items.All(candidate => candidate.Id != itemId))
                throw new DomainRuleViolation("procurement.purchase_order_source_line_not_found",
                    "A PO line references a request line outside the selected purchase request.");
            request.CreateItemPurchaseOrderDraft(itemId);
        }
    }

    private async Task RecordPurchaseRequestOrdersAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        if (order.SourcePurchaseRequestId is not { } requestId)
            return;

        var request = await db.PurchaseRequests
            .Include(item => item.Items)
            .SingleOrDefaultAsync(candidate => candidate.Id == requestId, cancellationToken)
            .ConfigureAwait(false);
        if (request is null)
            return;

        foreach (var item in request.Items)
        {
            var orderedQuantity = order.CurrentVersion.Lines
                .Where(line => line.PurchaseRequestLineId == item.Id)
                .Sum(line => line.Quantity);
            var delta = orderedQuantity - item.OrderedQuantity.Amount;
            if (delta <= 0m)
                continue;
            if (item.Status != PurchaseRequestItemStatus.PoDraft)
                request.CreateItemPurchaseOrderDraft(item.Id);
            request.RecordItemOrder(item.Id, new Quantity(delta, item.RequestedQuantity.Unit));
        }
    }

    private async Task PublishEventsAsync(PurchaseOrder order, Guid actorId, CancellationToken cancellationToken)
    {
        var outbox = new EfOutboxWriter(db, tenantContext, clock);
        foreach (var integrationEvent in order.DrainIntegrationEvents())
        {
            switch (integrationEvent)
            {
                case PurchaseOrderIssuedV1 issued:
                    outbox.Publish(issued, order.ProjectId, actorId);
                    break;
                case PurchaseOrderChangedV1 changed:
                    outbox.Publish(changed, order.ProjectId, actorId);
                    break;
                case PurchaseOrderCancelledV1 cancelled:
                    outbox.Publish(cancelled, order.ProjectId, actorId);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Purchase order '{order.Id}' produced an unknown integration event '{integrationEvent.GetType().Name}'.");
            }
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private IQueryable<PurchaseOrder> QueryWithVersions() => db.PurchaseOrders
        .Include(order => order.Versions)
        .ThenInclude(version => version.Lines)
        .ThenInclude(line => line.Schedule);

    private async Task<Error?> CheckWorkPackagesAsync(
        Guid projectId,
        IReadOnlyList<PurchaseOrderLineRequest> lines,
        CancellationToken cancellationToken)
    {
        var workPackageIds = lines.Select(line => line.WorkPackageId).Distinct().ToArray();
        var known = await db.WorkPackages
            .AsNoTracking()
            .Where(workPackage => workPackageIds.Contains(workPackage.WorkPackageId))
            .Select(workPackage => new { workPackage.WorkPackageId, workPackage.ProjectId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (known.Count != workPackageIds.Length ||
            known.Any(workPackage => workPackage.ProjectId != projectId))
        {
            return Error.Validation(
                ProcurementErrorCodes.WorkPackageProjectMismatch,
                "Every work package must exist for the active tenant and belong to the request project.");
        }

        return null;
    }

    private async Task<Error?> ValidateOrderOriginAsync(
        CreatePurchaseOrderRequest request,
        PurchaseOrderOrigin origin,
        CancellationToken cancellationToken)
    {
        if (origin == PurchaseOrderOrigin.Manual)
        {
            return null;
        }

        if (origin == PurchaseOrderOrigin.PurchaseRequest)
        {
            if (request.SourcePurchaseRequestId is not Guid purchaseRequestId ||
                request.SourceRfqId.HasValue || request.SourceQuoteId.HasValue)
            {
                return Error.Validation(
                    "procurement.purchase_order_source_invalid",
                    "A purchase-request PO must reference exactly one purchase request.");
            }

            var purchaseRequest = await db.PurchaseRequests
                .Include(candidate => candidate.Items)
                .SingleOrDefaultAsync(candidate => candidate.Id == purchaseRequestId, cancellationToken)
                .ConfigureAwait(false);
            if (purchaseRequest is null)
            {
                return Error.NotFound(
                    "procurement.purchase_request_not_found",
                    "The source purchase request was not found in this tenant.");
            }

            if (purchaseRequest.ProjectId != request.ProjectId ||
                purchaseRequest.Status is not (PurchaseRequestStatus.Approved or PurchaseRequestStatus.PartlyOrdered))
            {
                return Error.Conflict(
                    "procurement.purchase_request_not_orderable",
                    "The source purchase request must belong to this project and be approved with remaining quantities.");
            }

            var sourceLines = purchaseRequest.Items.ToDictionary(line => line.Id);
            var poLines = request.Version.Lines;
            if (poLines.Any(line => line.PurchaseRequestLineId is null || line.QuoteLineId.HasValue) ||
                poLines.Select(line => line.PurchaseRequestLineId!.Value).Distinct().Count() != poLines.Count)
            {
                return Error.Validation(
                    "procurement.purchase_order_source_lines_invalid",
                    "Every PO line from a purchase request must reference one distinct request line and no quote line.");
            }

            var committed = await PurchaseRequestCommitments.GetCommittedQuantitiesAsync(
                db, sourceLines.Keys.ToArray(), excludePurchaseOrderId: null, cancellationToken).ConfigureAwait(false);
            foreach (var poLine in poLines)
            {
                if (!sourceLines.TryGetValue(poLine.PurchaseRequestLineId!.Value, out var sourceLine))
                {
                    return Error.Validation(
                        "procurement.purchase_order_source_line_not_found",
                        "A PO line references a request line outside the selected purchase request.");
                }

                var routeError = ValidateRequestLineRoute(sourceLine);
                if (routeError is not null)
                {
                    return routeError;
                }

                if (sourceLine.WorkPackageId != poLine.WorkPackageId ||
                    sourceLine.CostCodeId != poLine.CostCodeId ||
                    sourceLine.MaterialId != poLine.MaterialId ||
                    !string.Equals(sourceLine.RequestedQuantity.Unit, poLine.UnitCode, StringComparison.OrdinalIgnoreCase) ||
                    poLine.Quantity <= 0m)
                {
                    return Error.Validation(
                        "procurement.purchase_order_exceeds_request",
                        "PO line project coding, material, unit or quantity does not match the remaining approved request line.");
                }

                var used = Math.Max(committed.GetValueOrDefault(sourceLine.Id), sourceLine.OrderedQuantity.Amount);
                if (poLine.Quantity > sourceLine.RequestedQuantity.Amount - used)
                {
                    return Error.Validation(
                        "procurement.purchase_order_exceeds_request",
                        "The purchase order quantity, together with other open purchase orders, exceeds the requested request quantity.");
                }
            }

            return null;
        }

        if (request.SourcePurchaseRequestId.HasValue ||
            request.SourceRfqId is not Guid rfqId ||
            request.SourceQuoteId is not Guid quoteId)
        {
            return Error.Validation(
                "procurement.purchase_order_source_invalid",
                "An awarded-RFQ PO must reference exactly one RFQ and its winning quote.");
        }

        var rfq = await db.Rfqs
            .Include(candidate => candidate.Lines)
            .Include(candidate => candidate.Quotes)
                .ThenInclude(quote => quote.Lines)
            .SingleOrDefaultAsync(candidate => candidate.Id == rfqId, cancellationToken)
            .ConfigureAwait(false);
        if (rfq is null)
        {
            return Error.NotFound("procurement.rfq_not_found", "The source RFQ was not found in this tenant.");
        }

        if (rfq.ProjectId != request.ProjectId || rfq.Status != RfqStatus.Awarded)
        {
            return Error.Conflict(
                "procurement.rfq_not_awarded",
                "The source RFQ must belong to this project and have an awarded quote.");
        }

        var selectedQuote = rfq.Quotes.SingleOrDefault(candidate =>
            candidate.Id == quoteId && candidate.IsCurrent && candidate.Status == QuoteStatus.Selected);
        if (selectedQuote is null || selectedQuote.SupplierId != request.SupplierId)
        {
            return Error.Validation(
                "procurement.purchase_order_award_supplier_mismatch",
                "The PO supplier must be the supplier of the current winning quote.");
        }

        if (!string.Equals(selectedQuote.Currency, request.Version.Currency, StringComparison.OrdinalIgnoreCase) ||
            selectedQuote.FxRate != request.Version.FxRate)
        {
            return Error.Validation(
                "procurement.purchase_order_award_currency_mismatch",
                "The PO currency and exchange rate must match the awarded quote.");
        }

        var rfqLines = rfq.Lines.ToDictionary(line => line.Id);
        var selectedQuoteLines = selectedQuote.Lines.ToDictionary(line => line.Id);
        var poQuoteLineIds = request.Version.Lines.Select(line => line.QuoteLineId).ToArray();
        if (poQuoteLineIds.Any(id => id is null) ||
            poQuoteLineIds.Select(id => id!.Value).Distinct().Count() != poQuoteLineIds.Length ||
            !selectedQuoteLines.Keys.ToHashSet().SetEquals(poQuoteLineIds.Select(id => id!.Value)))
        {
            return Error.Validation(
                "procurement.purchase_order_award_lines_invalid",
                "Every awarded quote line must appear exactly once in the PO.");
        }

        foreach (var poLine in request.Version.Lines)
        {
            var quoteLine = selectedQuoteLines[poLine.QuoteLineId!.Value];
            if (!rfqLines.TryGetValue(quoteLine.RfqLineId, out var sourceLine) ||
                poLine.PurchaseRequestLineId != sourceLine.PurchaseRequestLineId ||
                poLine.MaterialId != sourceLine.MaterialId ||
                poLine.WorkPackageId != sourceLine.WorkPackageId ||
                poLine.CostCodeId != sourceLine.CostCodeId ||
                poLine.Quantity != quoteLine.Quantity ||
                !string.Equals(poLine.UnitCode, sourceLine.UnitCode, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(poLine.Description, sourceLine.Description, StringComparison.Ordinal) ||
                poLine.UnitPrice != quoteLine.UnitPrice ||
                poLine.DiscountPct != quoteLine.DiscountPct ||
                poLine.VatRatePct != quoteLine.VatRatePct)
            {
                return Error.Validation(
                    "procurement.purchase_order_award_line_mismatch",
                    "PO line data must match the selected quote and its RFQ line.");
            }
        }

        var requestedLineIds = rfq.Lines.Select(line => line.PurchaseRequestLineId).Distinct().ToArray();
        var requestLines = await db.PurchaseRequestLines
            .AsNoTracking()
            .Where(item => requestedLineIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken)
            .ConfigureAwait(false);
        var committedQuantities = await PurchaseRequestCommitments.GetCommittedQuantitiesAsync(
            db, requestedLineIds, excludePurchaseOrderId: null, cancellationToken).ConfigureAwait(false);
        foreach (var poLine in request.Version.Lines)
        {
            var rfqLine = rfqLines[selectedQuoteLines[poLine.QuoteLineId!.Value].RfqLineId];
            if (!requestLines.TryGetValue(rfqLine.PurchaseRequestLineId, out var requestLine))
            {
                return Error.Conflict(
                    "procurement.purchase_request_not_found",
                    "The request line behind the awarded quote was not found in this tenant.");
            }

            if (requestLine.SourcingRoute != SourcingRoute.ManualRfq)
            {
                return Error.Conflict(
                    "procurement.purchase_order_sourcing_route_mismatch",
                    "Only a manual-RFQ request line can create an awarded-RFQ purchase order.");
            }

            var routeError = ValidateRequestLineRoute(requestLine);
            if (routeError is not null)
            {
                return routeError;
            }

            var used = Math.Max(committedQuantities.GetValueOrDefault(requestLine.Id), requestLine.OrderedQuantity.Amount);
            if (poLine.Quantity > requestLine.RequestedQuantity.Amount - used)
            {
                return Error.Validation(
                    "procurement.purchase_order_exceeds_request",
                    "The awarded purchase order quantity, together with other open purchase orders, exceeds the requested request quantity.");
            }
        }

        return null;
    }

    private static Error? ValidateRequestLineRoute(PurchaseRequestItem sourceLine, bool allowPurchaseOrderDraft = false)
    {
        if (sourceLine.SourcingRoute == SourcingRoute.FrameworkCallOff)
        {
            return Error.Validation(
                "procurement.sourcing_route_unsupported",
                "Framework call-off sourcing is not supported yet.");
        }

        if (sourceLine.SourcingRoute == SourcingRoute.AutoSourcing)
        {
            return Error.Conflict(
                "procurement.purchase_order_sourcing_route_mismatch",
                "Auto-sourcing request lines are not ordered through a manual purchase-order draft.");
        }

        if (sourceLine.Status == PurchaseRequestItemStatus.InSourcing &&
            sourceLine.SourcingRoute != SourcingRoute.DirectPo)
        {
            return Error.Conflict(
                "procurement.purchase_order_sourcing_route_mismatch",
                "A purchase-request line still in sourcing can create a purchase order only when its route is direct_po.");
        }

        if (sourceLine.Status == PurchaseRequestItemStatus.AwaitingReview &&
            sourceLine.SourcingRoute != SourcingRoute.ManualRfq)
        {
            return Error.Conflict(
                "procurement.purchase_order_sourcing_route_mismatch",
                "Only a reviewed manual-RFQ line can create a purchase order.");
        }

        var allowedStatus = allowPurchaseOrderDraft
            ? sourceLine.Status is PurchaseRequestItemStatus.InSourcing or PurchaseRequestItemStatus.AwaitingReview
                or PurchaseRequestItemStatus.PoDraft or PurchaseRequestItemStatus.Ordered or PurchaseRequestItemStatus.PartlyDelivered
            : sourceLine.Status is PurchaseRequestItemStatus.InSourcing or PurchaseRequestItemStatus.AwaitingReview
                or PurchaseRequestItemStatus.Ordered or PurchaseRequestItemStatus.PartlyDelivered;
        if (!allowedStatus)
        {
            return Error.Conflict(
                "procurement.purchase_order_request_line_not_ready",
                "The purchase-request line is not ready for a purchase order.");
        }

        if (sourceLine.Status is PurchaseRequestItemStatus.Ordered or PurchaseRequestItemStatus.PartlyDelivered &&
            sourceLine.OrderedQuantity.Amount >= sourceLine.RequestedQuantity.Amount)
        {
            return Error.Conflict(
                "procurement.purchase_order_request_line_not_ready",
                "The purchase-request line has no remaining quantity.");
        }

        return null;
    }

    private async Task EnsureVersionWithinRequestAsync(
        PurchaseOrder order,
        PurchaseOrderVersionInput version,
        CancellationToken cancellationToken)
    {
        var lineIds = version.Lines
            .Where(line => line.PurchaseRequestLineId.HasValue)
            .Select(line => line.PurchaseRequestLineId!.Value)
            .Distinct()
            .ToArray();
        if (lineIds.Length == 0)
            return;

        var requestLines = await db.PurchaseRequestLines
            .AsNoTracking()
            .Where(item => lineIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken)
            .ConfigureAwait(false);
        var committedByOthers = await PurchaseRequestCommitments.GetCommittedQuantitiesAsync(
            db, lineIds, excludePurchaseOrderId: order.Id, cancellationToken).ConfigureAwait(false);
        var ownRecorded = new Dictionary<Guid, decimal>();
        if (order.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.PendingApproval or PurchaseOrderStatus.Cancelled))
        {
            foreach (var currentLine in order.CurrentVersion.Lines.Where(line => line.PurchaseRequestLineId.HasValue))
            {
                var currentLineId = currentLine.PurchaseRequestLineId!.Value;
                ownRecorded[currentLineId] = ownRecorded.GetValueOrDefault(currentLineId) + currentLine.Quantity;
            }
        }

        foreach (var line in version.Lines.Where(line => line.PurchaseRequestLineId.HasValue))
        {
            var lineId = line.PurchaseRequestLineId!.Value;
            if (!requestLines.TryGetValue(lineId, out var source))
            {
                throw new DomainRuleViolation("procurement.purchase_order_source_line_not_found",
                    "A PO line references a missing purchase-request line.");
            }

            if (order.SourcePurchaseRequestId is Guid sourceRequestId && source.PurchaseRequestId != sourceRequestId)
            {
                throw new DomainRuleViolation("procurement.purchase_order_source_line_not_found",
                    "A PO line references a request line outside the selected purchase request.");
            }

            if (order.Origin is PurchaseOrderOrigin.PurchaseRequest or PurchaseOrderOrigin.RfqAward)
            {
                if (order.Origin == PurchaseOrderOrigin.RfqAward && source.SourcingRoute != SourcingRoute.ManualRfq)
                {
                    throw new DomainRuleViolation("procurement.purchase_order_sourcing_route_mismatch",
                        "Only a manual-RFQ request line can stay on an awarded-RFQ purchase order.");
                }

                var routeError = ValidateRequestLineRoute(source, allowPurchaseOrderDraft: true);
                if (routeError is not null)
                {
                    throw new DomainRuleViolation(routeError.Code, routeError.Message);
                }
            }

            var usedByOthers = Math.Max(
                committedByOthers.GetValueOrDefault(lineId),
                Math.Max(0m, source.OrderedQuantity.Amount - ownRecorded.GetValueOrDefault(lineId)));
            if (line.Quantity <= 0m || line.Quantity > source.RequestedQuantity.Amount - usedByOthers)
            {
                throw new DomainRuleViolation("procurement.purchase_order_exceeds_request",
                    "The purchase order quantity, together with other open purchase orders, exceeds the requested request quantity.");
            }
        }
    }

    private static Error? ValidateVersion(PurchaseOrderVersionRequest? request)
    {
        if (request is null || request.Lines is null || request.Lines.Count is < 1 or > MaximumLines)
        {
            return Error.Validation(
                "procurement.purchase_order_lines_invalid",
                $"A purchase order must contain between 1 and {MaximumLines} lines.");
        }

        if (request.Currency is not { Length: 3 } || !request.Currency.All(char.IsAsciiLetter) ||
            request.FxRate <= 0m || request.OrderDate == default)
        {
            return Error.Validation(
                "procurement.purchase_order_values_invalid",
                "Currency, exchange rate and order date are required.");
        }

        foreach (var line in request.Lines)
        {
            if (line is null || line.Schedule is null)
            {
                return Error.Validation(
                    "procurement.purchase_order_line_invalid",
                    "Every line needs a delivery schedule.");
            }
        }

        return null;
    }

    private static PurchaseOrderVersionInput ToVersionInput(PurchaseOrderVersionRequest request) =>
        new(
            request.OrderDate,
            request.Currency,
            request.FxRate,
            request.HeaderDiscountAmount,
            request.TransportAmount,
            request.TransportVatRatePct,
            request.Lines.Select(line => new PurchaseOrderLineInput(
                line.PurchaseRequestLineId,
                line.QuoteLineId,
                line.MaterialId,
                line.Description,
                line.Quantity,
                line.UnitCode,
                line.UnitPrice,
                line.DiscountPct,
                line.VatRatePct,
                line.WorkPackageId,
                line.CostCodeId,
                line.NeededByDate,
                line.Schedule.Select(slot => new PurchaseOrderDeliverySlotInput(
                    slot.PlannedDate, slot.PlannedQuantity)).ToArray(),
                line.ReceiptRequired,
                line.LeadTimeDays)).ToArray(),
            request.PaymentTermsCode,
            request.CreditDays,
            request.OtherChargesAmount);

    private static PurchaseOrderDetails ToDetails(PurchaseOrder order) => new(
        order.Id,
        order.PoNumber,
        order.ProjectId,
        order.SupplierId,
        ToSnakeCase(order.Origin.ToString()),
        order.SourcePurchaseRequestId,
        order.SourceRfqId,
        order.SourceQuoteId,
        ToSnakeCase(order.Status.ToString()),
        order.CurrentVersionNo,
        order.PendingVersionNo,
        order.ApprovalInstanceId,
        order.IssuedAt,
        order.IssuedBy,
        order.CancelReason,
        order.RowVersion,
        order.Versions
            .OrderBy(version => version.VersionNo)
            .Select(version => new PurchaseOrderVersionDetails(
                version.Id,
                version.VersionNo,
                ToSnakeCase(version.Status.ToString()),
                version.OrderDate,
                version.Currency,
                version.PaymentTermsCode,
                version.CreditDays,
                version.FxRate,
                version.HeaderDiscountAmount,
                version.TransportAmount,
                version.TransportVatRatePct,
                version.SubtotalAmount,
                version.VatAmount,
                version.TotalAmount,
                version.BaseTotalAmount,
                version.OtherChargesAmount,
                ToSnakeCase(version.BudgetDecision.ToString()),
                version.ChangeReason,
                version.ApprovedBy,
                version.ApprovedAt,
                version.Lines
                    .OrderBy(line => line.LineNo)
                    .Select(line => new PurchaseOrderLineDetails(
                        line.Id,
                        line.LineNo,
                        line.PurchaseRequestLineId,
                        line.QuoteLineId,
                        line.MaterialId,
                        line.Description,
                        line.Quantity,
                        line.UnitCode,
                        line.UnitPrice,
                        line.DiscountPct,
                        line.VatRatePct,
                        line.LineAmount,
                        line.LineVatAmount,
                        line.WorkPackageId,
                        line.CostCodeId,
                        line.NeededByDate,
                        line.ReceiptRequired,
                        line.LeadTimeDays,
                        line.Schedule
                            .OrderBy(slot => slot.PlannedDate)
                            .Select(slot => new PurchaseOrderDeliverySlotDetails(
                                slot.PlannedDate, slot.PlannedQuantity))
                            .ToArray()))
                    .ToArray()))
            .ToArray());

    private static Error NotFound() => Error.NotFound(
        "procurement.purchase_order_not_found", "The purchase order was not found.");

    private static Error PreconditionFailed() => Error.PreconditionFailed(
        "concurrency.precondition_failed", "The purchase order has changed.");

    private static string ToPascalCase(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var parts = value.Trim().Split('_', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(parts.Select(part =>
            char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }

    private static string ToSnakeCase(string value)
    {
        var chars = new List<char>(value.Length + 4);
        foreach (var character in value)
        {
            if (char.IsUpper(character) && chars.Count > 0)
            {
                chars.Add('_');
            }

            chars.Add(char.ToLowerInvariant(character));
        }

        return new string(chars.ToArray());
    }
}
