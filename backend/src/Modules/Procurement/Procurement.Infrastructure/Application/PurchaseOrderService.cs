using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.Suppliers;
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

        return await MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            order =>
            {
                order.ReplaceDraftVersion(ToVersionInput(request), actorId, clock.UtcNow);
                return Task.CompletedTask;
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
                var supplierBlocked = await db.SupplierProfiles
                    .AsNoTracking()
                    .Where(profile => profile.PartyId == order.SupplierId)
                    .Select(profile => profile.Status)
                    .SingleOrDefaultAsync(cancellationToken)
                    .ConfigureAwait(false) == SupplierProfileStatus.Blocked;

                var periodOpen = await periods
                    .IsOpenAsync(order.ProjectId, order.CurrentVersion.OrderDate, cancellationToken)
                    .ConfigureAwait(false);

                order.Issue(actorId, supplierBlocked, periodOpen, clock.UtcNow);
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

        return await MutateAsync(
            actorId,
            purchaseOrderId,
            expectedVersion,
            order =>
            {
                order.ReplaceAmendment(ToVersionInput(request), actorId, clock.UtcNow);
                return Task.CompletedTask;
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
            order =>
            {
                // Goods receipts and supplier invoices belong to PRC-409/410; until those producers
                // exist, nothing in Procurement records them, so a cancellation sees none.
                order.Cancel(request?.Reason ?? string.Empty, hasReceipts: false, hasInvoices: false, actorId, clock.UtcNow);
                return Task.CompletedTask;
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
            request.CreditDays);

    private static PurchaseOrderDetails ToDetails(PurchaseOrder order) => new(
        order.Id,
        order.PoNumber,
        order.ProjectId,
        order.SupplierId,
        ToSnakeCase(order.Origin.ToString()),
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
