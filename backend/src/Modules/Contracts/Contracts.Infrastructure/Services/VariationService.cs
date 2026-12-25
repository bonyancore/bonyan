using System.Text.Json;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class VariationService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IProjectVisibilityService projectVisibility,
    TimeProvider timeProvider) : IVariationService
{
    public async Task<Result<VariationOrderListResponse>> ListAllAsync(
        Guid actorId,
        Guid? projectId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderListResponse>(TenantRequired());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (projectId.HasValue && projectId.Value != Guid.Empty && !vis.CanAccess(projectId.Value))
            return Result.Failure<VariationOrderListResponse>(ProjectDenied());

        var contractsQuery = db.Contracts.AsNoTracking();
        if (projectId.HasValue && projectId.Value != Guid.Empty)
        {
            contractsQuery = contractsQuery.Where(c => c.ProjectId == projectId.Value);
        }

        var contracts = await contractsQuery
            .Select(c => new { c.Id, c.ProjectId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var allowedContractIds = contracts
            .Where(c => vis.CanAccess(c.ProjectId))
            .Select(c => c.Id)
            .ToHashSet();

        if (allowedContractIds.Count == 0)
        {
            return Result.Success(new VariationOrderListResponse([], includeAmounts ? 0m : null, includeAmounts ? 0m : null));
        }

        var query = db.VariationOrders.AsNoTracking().Where(v => allowedContractIds.Contains(v.ContractId));
        if (!string.IsNullOrWhiteSpace(status))
        {
            VariationOrderStatus parsedStatus;
            try
            {
                parsedStatus = VariationOrderEnumExtensions.ParseStatus(status);
            }
            catch (DomainRuleViolation ex)
            {
                return Result.Failure<VariationOrderListResponse>(Error.Validation(ex.Code, ex.Message));
            }
            query = query.Where(v => v.Status == parsedStatus);
        }

        var rows = await query
            .OrderByDescending(v => v.CreatedAt)
            .ThenBy(v => v.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var items = rows.Select(r => ToDto(r, includeAmounts)).ToArray();
        decimal? pendingExposure = includeAmounts
            ? rows.Where(r => r.Status == VariationOrderStatus.Submitted).Sum(r => r.EstimatedAmount)
            : null;
        decimal? approvedTotal = includeAmounts
            ? rows.Where(r => r.Status == VariationOrderStatus.Approved).Sum(r => r.ApprovedAmount ?? 0m)
            : null;

        return Result.Success(new VariationOrderListResponse(items, pendingExposure, approvedTotal));
    }

    public async Task<Result<VariationOrderListResponse>> ListAsync(
        Guid actorId,
        Guid contractId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderListResponse>(TenantRequired());

        var contract = await db.Contracts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);
        if (contract is null)
            return Result.Failure<VariationOrderListResponse>(ContractNotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
            return Result.Failure<VariationOrderListResponse>(ProjectDenied());

        var query = db.VariationOrders.AsNoTracking().Where(v => v.ContractId == contractId);
        if (!string.IsNullOrWhiteSpace(status))
        {
            VariationOrderStatus parsedStatus;
            try
            {
                parsedStatus = VariationOrderEnumExtensions.ParseStatus(status);
            }
            catch (DomainRuleViolation ex)
            {
                return Result.Failure<VariationOrderListResponse>(Error.Validation(ex.Code, ex.Message));
            }
            query = query.Where(v => v.Status == parsedStatus);
        }

        var rows = await query
            .OrderByDescending(v => v.CreatedAt)
            .ThenBy(v => v.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var items = rows.Select(r => ToDto(r, includeAmounts)).ToArray();
        decimal? pendingExposure = includeAmounts
            ? rows.Where(r => r.Status == VariationOrderStatus.Submitted).Sum(r => r.EstimatedAmount)
            : null;
        decimal? approvedTotal = includeAmounts
            ? rows.Where(r => r.Status == VariationOrderStatus.Approved).Sum(r => r.ApprovedAmount ?? 0m)
            : null;

        return Result.Success(new VariationOrderListResponse(items, pendingExposure, approvedTotal));
    }

    public async Task<Result<VariationOrderDto>> GetAsync(
        Guid actorId,
        Guid id,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderDto>(TenantRequired());

        var row = await db.VariationOrders.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == id, ct)
            .ConfigureAwait(false);
        if (row is null)
            return Result.Failure<VariationOrderDto>(NotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(row.ProjectId))
            return Result.Failure<VariationOrderDto>(ProjectDenied());

        return Result.Success(ToDto(row, includeAmounts));
    }

    public async Task<Result<VariationOrderDto>> CreateAsync(
        Guid actorId,
        Guid contractId,
        CreateVariationOrderRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderDto>(TenantRequired());

        var contract = await db.Contracts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);
        if (contract is null)
            return Result.Failure<VariationOrderDto>(ContractNotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
            return Result.Failure<VariationOrderDto>(ProjectDenied());

        VariationOrder variation;
        try
        {
            var type = VariationOrderEnumExtensions.ParseType(request.VariationType);
            var id = Guid.CreateVersion7();
            var number = $"VO-{timeProvider.GetUtcNow():yyyyMMdd}-{id.ToString("N")[..6].ToUpperInvariant()}";
            variation = VariationOrder.Create(
                id,
                tenantContext.Current,
                number,
                contract.Id,
                contract.ProjectId,
                request.Title,
                request.Description,
                type,
                request.EstimatedAmount,
                contract.Currency,
                request.TimeImpactDays,
                request.BoqItemId,
                request.ReferenceDoc,
                actorId,
                timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<VariationOrderDto>(Error.Validation(ex.Code, ex.Message));
        }

        db.VariationOrders.Add(variation);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(variation, includeAmounts));
    }

    public async Task<Result<VariationOrderDto>> UpdateAsync(
        Guid actorId,
        Guid id,
        UpdateVariationOrderRequest request,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderDto>(TenantRequired());

        var variation = await db.VariationOrders.FirstOrDefaultAsync(v => v.Id == id, ct).ConfigureAwait(false);
        if (variation is null)
            return Result.Failure<VariationOrderDto>(NotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(variation.ProjectId))
            return Result.Failure<VariationOrderDto>(ProjectDenied());

        if (variation.RowVersion != expectedRowVersion)
            return Result.Failure<VariationOrderDto>(Conflict());

        try
        {
            var parsedType = request.VariationType is null ? (VariationOrderType?)null : VariationOrderEnumExtensions.ParseType(request.VariationType);
            variation.UpdateDraft(
                request.Title,
                request.Description,
                parsedType,
                request.EstimatedAmount,
                request.TimeImpactDays,
                request.BoqItemId,
                request.ReferenceDoc,
                actorId,
                timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<VariationOrderDto>(Error.Validation(ex.Code, ex.Message));
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(variation, includeAmounts));
    }

    public async Task<Result<VariationOrderDto>> SubmitAsync(
        Guid actorId,
        Guid id,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderDto>(TenantRequired());

        var variation = await db.VariationOrders.FirstOrDefaultAsync(v => v.Id == id, ct).ConfigureAwait(false);
        if (variation is null)
            return Result.Failure<VariationOrderDto>(NotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(variation.ProjectId))
            return Result.Failure<VariationOrderDto>(ProjectDenied());

        if (variation.RowVersion != expectedRowVersion)
            return Result.Failure<VariationOrderDto>(Conflict());

        try
        {
            variation.Submit(actorId, timeProvider.GetUtcNow());
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<VariationOrderDto>(Error.Validation(ex.Code, ex.Message));
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(variation, includeAmounts));
    }

    public async Task<Result<VariationOrderDto>> ApproveAsync(
        Guid actorId,
        Guid id,
        ApproveVariationOrderRequest request,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderDto>(TenantRequired());

        var variation = await db.VariationOrders.FirstOrDefaultAsync(v => v.Id == id, ct).ConfigureAwait(false);
        if (variation is null)
            return Result.Failure<VariationOrderDto>(NotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(variation.ProjectId))
            return Result.Failure<VariationOrderDto>(ProjectDenied());

        if (variation.RowVersion != expectedRowVersion)
            return Result.Failure<VariationOrderDto>(Conflict());

        var now = timeProvider.GetUtcNow();
        try
        {
            variation.Approve(request.ApprovedAmount, request.Reason, actorId, now);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<VariationOrderDto>(Error.Validation(ex.Code, ex.Message));
        }

        var evt = new VariationOrderApprovedV1(
            variation.Id,
            variation.VariationNumber,
            variation.ContractId,
            variation.ProjectId,
            variation.VariationType.ToDbString(),
            variation.ApprovedAmount!.Value,
            variation.Currency,
            variation.TimeImpactDays,
            variation.BoqItemId,
            actorId,
            now);

        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TenantId = variation.TenantId.Value,
            ProjectId = variation.ProjectId,
            ActorId = actorId,
            AggregateType = "variation_order",
            AggregateId = variation.Id,
            AggregateVersion = 1,
            Type = VariationOrderApprovedV1.EventTypeName,
            Payload = JsonSerializer.Serialize(evt),
            OccurredAt = now
        });

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(variation, includeAmounts));
    }

    public async Task<Result<VariationOrderDto>> RejectAsync(
        Guid actorId,
        Guid id,
        RejectVariationOrderRequest request,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<VariationOrderDto>(TenantRequired());

        var variation = await db.VariationOrders.FirstOrDefaultAsync(v => v.Id == id, ct).ConfigureAwait(false);
        if (variation is null)
            return Result.Failure<VariationOrderDto>(NotFound());

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(variation.ProjectId))
            return Result.Failure<VariationOrderDto>(ProjectDenied());

        if (variation.RowVersion != expectedRowVersion)
            return Result.Failure<VariationOrderDto>(Conflict());

        try
        {
            variation.Reject(request.Reason, actorId, timeProvider.GetUtcNow());
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<VariationOrderDto>(Error.Validation(ex.Code, ex.Message));
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(variation, includeAmounts));
    }

    private static VariationOrderDto ToDto(VariationOrder v, bool includeAmounts) => new(
        v.Id,
        v.VariationNumber,
        v.ContractId,
        v.ProjectId,
        v.Title,
        v.Description,
        v.VariationType.ToDbString(),
        v.Status.ToDbString(),
        includeAmounts ? v.EstimatedAmount : null,
        includeAmounts ? v.ApprovedAmount : null,
        v.Currency,
        v.TimeImpactDays,
        v.BoqItemId,
        v.ReferenceDoc,
        v.SubmittedBy,
        v.SubmittedAt,
        v.DecidedBy,
        v.DecidedAt,
        v.DecisionReason,
        v.CreatedBy,
        v.CreatedAt,
        v.RowVersion);

    private static Error TenantRequired() => Error.Forbidden("platform.tenant_context_required", "An active tenant is required.");
    private static Error ContractNotFound() => Error.NotFound("contracts.contract_not_found", "The contract was not found.");
    private static Error NotFound() => Error.NotFound("contracts.variation_not_found", "The variation order was not found.");
    private static Error ProjectDenied() => Error.Forbidden("platform.project_access_denied", "Access to this project is denied.");
    private static Error Conflict() => Error.Conflict("platform.concurrency_conflict", "The variation order was modified by another request.");
}
