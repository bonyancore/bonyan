using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Procurement.Infrastructure.Application;

internal sealed class PurchaseRequestService(
    ProcurementDbContext db,
    IProcurementPlatformGateway platform,
    IRecordFileQuery files,
    ITenantContext tenantContext) : IPurchaseRequestService
{
    private const int MaximumLines = 100;

    public async Task<Result<PurchaseRequestDetails>> CreateAsync(
        Guid actorId,
        CreatePurchaseRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateCreate(actorId, request);
        if (validation is not null)
        {
            return Result.Failure<PurchaseRequestDetails>(validation);
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var tenantId = tenantContext.Current;
        var requestId = Guid.CreateVersion7();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var workPackageIds = request.Lines.Select(line => line.WorkPackageId).Distinct().ToArray();
            var workPackages = await db.WorkPackages
                .AsNoTracking()
                .Where(workPackage => workPackageIds.Contains(workPackage.WorkPackageId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (workPackages.Count != workPackageIds.Length ||
                workPackages.Any(workPackage => workPackage.ProjectId != request.ProjectId))
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                    ProcurementErrorCodes.WorkPackageProjectMismatch,
                    "Every work package must exist for the active tenant and belong to the request project."));
            }

            var prNumber = await platform.AllocatePurchaseRequestNumberAsync(
                db.Database.GetDbConnection(), transaction.GetDbTransaction(), requestId, cancellationToken)
                .ConfigureAwait(false);

            var aggregate = PurchaseRequest.CreateManual(
                requestId,
                tenantId,
                request.ProjectId,
                prNumber,
                actorId,
                request.Currency,
                request.Priority,
                request.Notes);

            foreach (var line in request.Lines)
            {
                var sourcingRoute = ParseSourcingRoute(line.SourcingRoute);
                var item = PurchaseRequestItem.CreateManual(
                    Guid.CreateVersion7(),
                    line.MaterialId,
                    line.ItemDescription,
                    new Quantity(line.Quantity, line.UnitCode),
                    line.WorkPackageId,
                    line.CostCodeId,
                    line.NeededByDate,
                    line.EstimatedUnitPrice,
                    line.ZoneId,
                    sourcingRoute);
                aggregate.AddItem(item);
            }

            db.PurchaseRequests.Add(aggregate);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(aggregate, includePrices: true);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(exception.Code, exception.Message));
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_input_invalid", exception.Message));
        }
        catch (OverflowException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_estimate_invalid", "The estimated request amount is too large."));
        }
    }

    public async Task<Result<PurchaseRequestDetails>> GetAsync(
        Guid requestId,
        bool includePrices,
        CancellationToken cancellationToken = default)
    {
        if (requestId == Guid.Empty)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_id_invalid", "The purchase request id is invalid."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var aggregate = await db.PurchaseRequests
            .AsNoTracking()
            .Include(purchaseRequest => purchaseRequest.Items)
            .SingleOrDefaultAsync(purchaseRequest => purchaseRequest.Id == requestId, cancellationToken)
            .ConfigureAwait(false);

        if (aggregate is null)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                "procurement.purchase_request_not_found", "The purchase request was not found."));
        }

        var details = ToDetails(aggregate, includePrices);
        var fileMetadata = await files.ListByEntityAsync(
            "procurement.purchase_request", requestId, cancellationToken).ConfigureAwait(false);
        var attachments = fileMetadata.Select(file => new PurchaseRequestAttachment(
            file.Id,
            file.OriginalName,
            null,
            file.CreatedAt,
            null)).ToArray();

        return Result.Success(details with { Attachments = attachments });
    }

    public async Task<Result<PurchaseRequestListPage>> ListAsync(
        Guid projectId,
        string? status,
        string? priority,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? search,
        int page,
        int pageSize,
        bool includePrices,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestListPage>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 200)
        {
            return Result.Failure<PurchaseRequestListPage>(Error.Validation(
                "procurement.purchase_request_list_filter_invalid",
                "Project and pagination values are invalid."));
        }

        PurchaseRequestStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = ToPascalCase(status);
            if (!Enum.TryParse<PurchaseRequestStatus>(normalized, out var parsed) || !Enum.IsDefined(parsed))
            {
                return Result.Failure<PurchaseRequestListPage>(Error.Validation(
                    "procurement.purchase_request_status_invalid",
                    "The purchase request status filter is invalid."));
            }

            parsedStatus = parsed;
        }

        string? normalizedPriority = null;
        if (!string.IsNullOrWhiteSpace(priority))
        {
            normalizedPriority = priority.Trim().ToLowerInvariant();
            if (normalizedPriority is not ("normal" or "urgent"))
            {
                return Result.Failure<PurchaseRequestListPage>(Error.Validation(
                    "procurement.purchase_request_priority_invalid",
                    "The purchase request priority filter is invalid."));
            }
        }

        var query = db.PurchaseRequests.AsNoTracking().Where(request => request.ProjectId == projectId);
        if (parsedStatus.HasValue)
        {
            query = query.Where(request => request.Status == parsedStatus.Value);
        }

        if (normalizedPriority is not null)
        {
            query = query.Where(request => request.Priority == normalizedPriority);
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value.ToDateTime(TimeOnly.MinValue);
            query = query.Where(request => request.CreatedAt >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value.ToDateTime(TimeOnly.MaxValue);
            query = query.Where(request => request.CreatedAt <= to);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(request =>
                (request.PrNumber != null && request.PrNumber.Contains(term)) ||
                (request.Notes != null && request.Notes.Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var aggregates = await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(request => request.Items)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var items = aggregates.Select(request => ToSummary(request, includePrices)).ToArray();
        return Result.Success(new PurchaseRequestListPage(items, page, pageSize, totalCount));
    }

    public async Task<Result<PurchaseRequestDetails>> SubmitAsync(
        Guid requestId,
        Guid actorId,
        bool includePrices,
        CancellationToken cancellationToken = default)
    {
        if (requestId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_identity_invalid", "The purchase request or actor id is invalid."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        var aggregate = await db.PurchaseRequests
            .Include(purchaseRequest => purchaseRequest.Items)
            .SingleOrDefaultAsync(purchaseRequest => purchaseRequest.Id == requestId, cancellationToken)
            .ConfigureAwait(false);

        if (aggregate is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                "procurement.purchase_request_not_found", "The purchase request was not found."));
        }

        if (aggregate.Status != PurchaseRequestStatus.Draft)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Conflict(
                "procurement.purchase_request_invalid_transition", "Only a draft purchase request can be submitted."));
        }

        var amount = aggregate.EstimatedAmount;
        if (amount is not (> 0m and <= PurchaseRequestItem.MaximumAmount) || aggregate.Currency is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_estimate_invalid",
                "A positive estimated amount and currency are required before submitting."));
        }

        var approval = await platform.RequestPurchaseApprovalAsync(
            db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            actorId,
            aggregate.Id,
            aggregate.ProjectId,
            amount.Value,
            aggregate.Currency,
            cancellationToken).ConfigureAwait(false);

        if (approval.IsFailure)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(approval.Error);
        }

        try
        {
            aggregate.SubmitForApproval(approval.Value, actorId);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(aggregate, includePrices);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    public async Task<Result<PurchaseRequestDetails>> UpdateAsync(
        Guid requestId,
        Guid actorId,
        UpdatePurchaseRequest request,
        bool includePrices,
        CancellationToken cancellationToken = default)
    {
        if (requestId == Guid.Empty || actorId == Guid.Empty || request is null)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_input_invalid", "A valid request id, actor, and body are required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (request.Currency is not { Length: 3 } || !request.Currency.All(char.IsAsciiLetter))
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_currency_invalid", "Currency must be a three-letter ISO code."));
        }

        if (request.Lines is null || request.Lines.Count is < 1 or > MaximumLines)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_lines_invalid", $"A request must contain between 1 and {MaximumLines} lines."));
        }

        foreach (var line in request.Lines)
        {
            if (line is null || line.WorkPackageId == Guid.Empty || line.CostCodeId == Guid.Empty ||
                line.MaterialId == Guid.Empty || line.ZoneId == Guid.Empty ||
                string.IsNullOrWhiteSpace(line.ItemDescription) ||
                string.IsNullOrWhiteSpace(line.UnitCode) || line.UnitCode.Length > 32 ||
                line.NeededByDate == default || line.Quantity <= 0m ||
                line.EstimatedUnitPrice is < 0m or > PurchaseRequestItem.MaximumAmount)
            {
                return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                    "procurement.purchase_request_line_invalid", "Each line must include valid item, quantity, unit, work package, cost code, needed-by date, and estimate values."));
            }

            if (!TryParseSourcingRoute(line.SourcingRoute, out _))
            {
                return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                    "procurement.sourcing_route_invalid", "Sourcing route must be auto_sourcing, manual_rfq, direct_po, or framework_call_off."));
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var aggregate = await db.PurchaseRequests
                .Include(purchaseRequest => purchaseRequest.Items)
                .SingleOrDefaultAsync(purchaseRequest => purchaseRequest.Id == requestId, cancellationToken)
                .ConfigureAwait(false);

            if (aggregate is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                    "procurement.purchase_request_not_found", "The purchase request was not found."));
            }

            if (aggregate.Status != PurchaseRequestStatus.Draft)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseRequestDetails>(Error.Conflict(
                    "procurement.purchase_request_invalid_transition", "Only a draft purchase request can be updated."));
            }

            var workPackageIds = request.Lines.Select(line => line.WorkPackageId).Distinct().ToArray();
            var workPackages = await db.WorkPackages
                .AsNoTracking()
                .Where(workPackage => workPackageIds.Contains(workPackage.WorkPackageId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (workPackages.Count != workPackageIds.Length ||
                workPackages.Any(workPackage => workPackage.ProjectId != aggregate.ProjectId))
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                    ProcurementErrorCodes.WorkPackageProjectMismatch,
                    "Every work package must exist for the active tenant and belong to the request project."));
            }

            aggregate.UpdateDraftContent(request.Currency, request.Priority, request.Notes);
            aggregate.ClearItems();
            foreach (var line in request.Lines)
            {
                var sourcingRoute = ParseSourcingRoute(line.SourcingRoute);
                var item = PurchaseRequestItem.CreateManual(
                    Guid.CreateVersion7(),
                    line.MaterialId,
                    line.ItemDescription,
                    new Quantity(line.Quantity, line.UnitCode),
                    line.WorkPackageId,
                    line.CostCodeId,
                    line.NeededByDate,
                    line.EstimatedUnitPrice,
                    line.ZoneId,
                    sourcingRoute);
                aggregate.AddItem(item);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(aggregate, includePrices);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(exception.Code, exception.Message));
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_input_invalid", exception.Message));
        }
        catch (OverflowException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_estimate_invalid", "The estimated request amount is too large."));
        }
    }

    public async Task<Result<PurchaseRequestDetails>> CancelAsync(
        Guid requestId,
        Guid actorId,
        CancelPurchaseRequest request,
        bool includePrices,
        CancellationToken cancellationToken = default)
    {
        if (requestId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_identity_invalid", "The purchase request or actor id is invalid."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var aggregate = await db.PurchaseRequests
            .Include(purchaseRequest => purchaseRequest.Items)
            .SingleOrDefaultAsync(purchaseRequest => purchaseRequest.Id == requestId, cancellationToken)
            .ConfigureAwait(false);
        if (aggregate is null)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                "procurement.purchase_request_not_found", "The purchase request was not found."));
        }

        try
        {
            aggregate.Cancel(request?.Reason ?? string.Empty);
            new EfOutboxWriter(db, tenantContext).Publish(
                new PurchaseRequestCancelledV1(requestId, aggregate.PrNumber ?? requestId.ToString(), aggregate.ProjectId, request?.Reason),
                projectId: aggregate.ProjectId,
                actorId: actorId);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDetails(aggregate, includePrices));
        }
        catch (DomainRuleViolation exception)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    public async Task<Result<PurchaseRequestDetails>> ClearDuplicateAsync(
        Guid requestId,
        Guid itemId,
        Guid actorId,
        ClearPurchaseRequestDuplicate request,
        bool includePrices,
        CancellationToken cancellationToken = default)
    {
        if (requestId == Guid.Empty || itemId == Guid.Empty || actorId == Guid.Empty)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(
                "procurement.purchase_request_identity_invalid", "The purchase request, line or actor id is invalid."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var aggregate = await db.PurchaseRequests
            .Include(purchaseRequest => purchaseRequest.Items)
            .SingleOrDefaultAsync(purchaseRequest => purchaseRequest.Id == requestId, cancellationToken)
            .ConfigureAwait(false);
        if (aggregate is null)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                "procurement.purchase_request_not_found", "The purchase request was not found."));
        }

        if (aggregate.Items.All(item => item.Id != itemId))
        {
            return Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                "procurement.purchase_request_line_not_found", "The purchase request line was not found."));
        }

        try
        {
            aggregate.ClearItemDuplicateFlag(itemId, request?.ReviewNote ?? string.Empty);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDetails(aggregate, includePrices));
        }
        catch (DomainRuleViolation exception)
        {
            return Result.Failure<PurchaseRequestDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    private static Error? ValidateCreate(Guid actorId, CreatePurchaseRequest? request)
    {
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty)
        {
            return Error.Validation(
                "procurement.purchase_request_input_invalid", "A valid actor, project, and request body are required.");
        }

        if (request.Currency is not { Length: 3 } || !request.Currency.All(char.IsAsciiLetter))
        {
            return Error.Validation(
                "procurement.purchase_request_currency_invalid", "Currency must be a three-letter ISO code.");
        }

        if (request.Lines is null || request.Lines.Count is < 1 or > MaximumLines)
        {
            return Error.Validation(
                "procurement.purchase_request_lines_invalid", $"A request must contain between 1 and {MaximumLines} lines.");
        }

        foreach (var line in request.Lines)
        {
            if (line is null || line.WorkPackageId == Guid.Empty || line.CostCodeId == Guid.Empty ||
                line.MaterialId == Guid.Empty || line.ZoneId == Guid.Empty ||
                string.IsNullOrWhiteSpace(line.ItemDescription) ||
                string.IsNullOrWhiteSpace(line.UnitCode) || line.UnitCode.Length > 32 ||
                line.NeededByDate == default || line.Quantity <= 0m ||
                line.EstimatedUnitPrice is < 0m or > PurchaseRequestItem.MaximumAmount)
            {
                return Error.Validation(
                    "procurement.purchase_request_line_invalid", "Each line must include valid item, quantity, unit, work package, cost code, needed-by date, and estimate values.");
            }

            if (!TryParseSourcingRoute(line.SourcingRoute, out _))
            {
                return Error.Validation(
                    "procurement.sourcing_route_invalid", "Sourcing route must be auto_sourcing, manual_rfq, direct_po, or framework_call_off.");
            }
        }

        return null;
    }

    private static PurchaseRequestDetails ToDetails(PurchaseRequest request, bool includePrices)
    {
        var lines = request.Items.Select(item => new PurchaseRequestLineDetails(
            item.Id,
            item.WorkPackageId,
            item.CostCodeId,
            item.MaterialId,
            item.Description,
            item.RequestedQuantity.Amount,
            item.RequestedQuantity.Unit,
            item.NeededByDate,
            includePrices ? item.EstimatedUnitPrice : null,
            item.ZoneId,
            ToSnakeCase(item.SourcingRoute.ToString()))).ToArray();

        return new PurchaseRequestDetails(
            request.Id,
            request.PrNumber,
            request.ProjectId,
            request.SiteRequestId,
            ToSnakeCase(request.Status.ToString()),
            request.RequestedBy,
            request.Priority,
            request.Notes,
            request.Currency,
            includePrices ? request.EstimatedAmount : null,
            request.ApprovalInstanceId,
            request.BudgetResult is { } budgetResult ? ToSnakeCase(budgetResult.ToString()) : null,
            request.RejectionReason,
            request.RowVersion,
            lines,
            Array.Empty<PurchaseRequestAttachment>(),
            Array.Empty<PurchaseRequestActivity>());
    }

    private static PurchaseRequestSummary ToSummary(PurchaseRequest request, bool includePrices) => new(
        request.Id,
        request.PrNumber,
        request.ProjectId,
        ToSnakeCase(request.Status.ToString()),
        request.Priority,
        request.Currency,
        includePrices ? request.EstimatedAmount : null,
        request.ApprovalInstanceId,
        request.RowVersion,
        request.RequestedBy,
        request.SiteRequestId,
        request.Items.Count == 0 ? null : request.Items.Min(item => item.NeededByDate),
        request.Items.FirstOrDefault()?.WorkPackageId,
        request.Items.FirstOrDefault()?.CostCodeId);

    private static SourcingRoute? ParseSourcingRoute(string? value) =>
        TryParseSourcingRoute(value, out var route)
            ? route
            : throw new DomainRuleViolation("procurement.sourcing_route_invalid",
                "Sourcing route must be auto_sourcing, manual_rfq, direct_po, or framework_call_off.");

    private static bool TryParseSourcingRoute(string? value, out SourcingRoute? route)
    {
        route = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (!Enum.TryParse<SourcingRoute>(trimmed, ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            var normalized = ToPascalCase(trimmed);
            if (!Enum.TryParse<SourcingRoute>(normalized, ignoreCase: true, out parsed) ||
                !Enum.IsDefined(parsed))
            {
                return false;
            }
        }

        route = parsed;
        return true;
    }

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
