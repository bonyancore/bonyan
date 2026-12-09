using Construction.Kernel;
using Construction.Kernel.Tenancy;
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
                var item = PurchaseRequestItem.CreateManual(
                    Guid.CreateVersion7(),
                    line.MaterialId,
                    line.ItemDescription,
                    new Quantity(line.Quantity, line.UnitCode),
                    line.WorkPackageId,
                    line.CostCodeId,
                    line.NeededByDate,
                    line.EstimatedUnitPrice,
                    line.ZoneId);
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

        return aggregate is null
            ? Result.Failure<PurchaseRequestDetails>(Error.NotFound(
                "procurement.purchase_request_not_found", "The purchase request was not found."))
            : Result.Success(ToDetails(aggregate, includePrices));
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
            item.ZoneId)).ToArray();

        return new PurchaseRequestDetails(
            request.Id,
            request.PrNumber,
            request.ProjectId,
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
            lines);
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
