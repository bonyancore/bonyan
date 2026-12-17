using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class BoqService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IWorkPackageDirectory workPackageDirectory,
    IUnitConverter unitConverter,
    IProjectVisibilityService projectVisibility) : IBoqService
{
    public async Task<Result<IReadOnlyList<BoqItemDto>>> ListFlatAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .Select(c => new { c.Id, c.ProjectId })
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<BoqItemDto>>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<IReadOnlyList<BoqItemDto>>(ForbiddenProject());
        }

        var items = await db.BoqItems
            .AsNoTracking()
            .Where(b => b.ContractId == contractId)
            .OrderBy(b => b.SortOrder)
            .ThenBy(b => b.ItemNo)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<BoqItemDto>>(items.Select(i => i.ToDto(includeAmounts)).ToList());
    }

    public async Task<Result<IReadOnlyList<BoqTreeNodeDto>>> ListTreeAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .Select(c => new { c.Id, c.ProjectId })
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<IReadOnlyList<BoqTreeNodeDto>>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<IReadOnlyList<BoqTreeNodeDto>>(ForbiddenProject());
        }

        var items = await db.BoqItems
            .AsNoTracking()
            .Where(b => b.ContractId == contractId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success(ContractsMapper.BuildTree(items, includeAmounts));
    }

    public async Task<Result<BoqMappingGapsDto>> GetMappingGapsAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .Select(c => new { c.Id, c.ProjectId })
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<BoqMappingGapsDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<BoqMappingGapsDto>(ForbiddenProject());
        }

        var leafItems = await db.BoqItems
            .AsNoTracking()
            .Where(b => b.ContractId == contractId && b.Kind != BoqItemKind.Group)
            .OrderBy(b => b.SortOrder)
            .ThenBy(b => b.ItemNo)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var unmapped = leafItems
            .Where(b => b.WorkPackageId == null)
            .Select(i => i.ToDto(includeAmounts))
            .ToList();

        var mappedWorkPackageIds = leafItems
            .Where(b => b.WorkPackageId.HasValue)
            .Select(b => b.WorkPackageId!.Value)
            .ToHashSet();

        var projectWorkPackageIds = await workPackageDirectory
            .ListActiveIdsByProjectAsync(contract.ProjectId, ct)
            .ConfigureAwait(false);

        var workPackagesWithoutBoq = projectWorkPackageIds
            .Where(wpId => !mappedWorkPackageIds.Contains(wpId))
            .ToList();

        return Result.Success(new BoqMappingGapsDto(unmapped, workPackagesWithoutBoq));
    }

    public async Task<Result<BoqItemDto>> CreateItemAsync(
        Guid contractId,
        Guid actorId,
        CreateBoqItemRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<BoqItemDto>(Error.Unauthorized("contracts.tenant_required", "Tenant context is required."));
        }

        var contract = await db.Contracts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<BoqItemDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<BoqItemDto>(ForbiddenProject());
        }

        if (contract.Status != ContractStatus.Draft)
        {
            return Result.Failure<BoqItemDto>(Conflict(ContractsErrorCodes.BoqLocked));
        }

        if (!ContractEnumExtensions.TryParseBoqItemKind(request.Kind, out var kind))
        {
            return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.BoqItemInvalid));
        }

        var trimmedNo = request.ItemNo?.Trim() ?? string.Empty;
        var duplicate = await db.BoqItems
            .AsNoTracking()
            .AnyAsync(b => b.ContractId == contractId && b.ItemNo == trimmedNo, ct)
            .ConfigureAwait(false);

        if (duplicate)
        {
            return Result.Failure<BoqItemDto>(Conflict(ContractsErrorCodes.DuplicateItemNo));
        }

        if (request.ParentId.HasValue)
        {
            var parent = await db.BoqItems
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == request.ParentId.Value && b.ContractId == contractId, ct)
                .ConfigureAwait(false);

            if (parent is null)
            {
                return Result.Failure<BoqItemDto>(NotFound(ContractsErrorCodes.BoqParentNotFound));
            }

            if (parent.Kind != BoqItemKind.Group)
            {
                return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.BoqInvalidHierarchy));
            }
        }

        if (kind.IsPricedLeaf())
        {
            if (!string.IsNullOrWhiteSpace(request.UnitCode))
            {
                var unitExists = await unitConverter.UnitExistsAsync(request.UnitCode.Trim(), ct).ConfigureAwait(false);
                if (!unitExists)
                {
                    return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.BoqItemInvalid));
                }
            }

            if (request.WorkPackageId.HasValue)
            {
                var wpValid = await workPackageDirectory
                    .ExistsInProjectAsync(contract.ProjectId, request.WorkPackageId.Value, ct)
                    .ConfigureAwait(false);

                if (!wpValid)
                {
                    return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.WpOtherProject));
                }
            }
        }

        var createResult = BoqItem.Create(
            tenantContext.Current,
            contractId,
            request.ParentId,
            trimmedNo,
            kind,
            request.DescriptionAr,
            request.DescriptionEn,
            request.UnitCode,
            request.OriginalQty,
            request.OriginalRate,
            request.WorkPackageId,
            request.CostCodeId,
            request.SortOrder,
            importBatchId: null,
            actorId,
            DateTimeOffset.UtcNow);

        if (createResult.IsFailure)
        {
            return Result.Failure<BoqItemDto>(createResult.Error);
        }

        db.BoqItems.Add(createResult.Value);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(createResult.Value.ToDto(includeAmounts));
    }

    public async Task<Result<BoqItemDto>> UpdateItemAsync(
        Guid contractId,
        Guid itemId,
        Guid actorId,
        UpdateBoqItemRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<BoqItemDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<BoqItemDto>(ForbiddenProject());
        }

        if (contract.Status != ContractStatus.Draft)
        {
            return Result.Failure<BoqItemDto>(Conflict(ContractsErrorCodes.BoqLocked));
        }

        var item = await db.BoqItems
            .FirstOrDefaultAsync(b => b.Id == itemId && b.ContractId == contractId, ct)
            .ConfigureAwait(false);

        if (item is null)
        {
            return Result.Failure<BoqItemDto>(NotFound(ContractsErrorCodes.BoqItemNotFound));
        }

        if (request.ParentId.HasValue)
        {
            if (request.ParentId.Value == itemId)
            {
                return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.BoqInvalidHierarchy));
            }

            var parent = await db.BoqItems
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == request.ParentId.Value && b.ContractId == contractId, ct)
                .ConfigureAwait(false);

            if (parent is null)
            {
                return Result.Failure<BoqItemDto>(NotFound(ContractsErrorCodes.BoqParentNotFound));
            }

            if (parent.Kind != BoqItemKind.Group)
            {
                return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.BoqInvalidHierarchy));
            }
        }

        if (item.Kind.IsPricedLeaf())
        {
            if (!string.IsNullOrWhiteSpace(request.UnitCode))
            {
                var unitExists = await unitConverter.UnitExistsAsync(request.UnitCode.Trim(), ct).ConfigureAwait(false);
                if (!unitExists)
                {
                    return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.BoqItemInvalid));
                }
            }

            if (request.WorkPackageId.HasValue)
            {
                var wpValid = await workPackageDirectory
                    .ExistsInProjectAsync(contract.ProjectId, request.WorkPackageId.Value, ct)
                    .ConfigureAwait(false);

                if (!wpValid)
                {
                    return Result.Failure<BoqItemDto>(Validation(ContractsErrorCodes.WpOtherProject));
                }
            }
        }

        var updateResult = item.Update(
            contract.Status,
            request.ParentId,
            request.DescriptionAr,
            request.DescriptionEn,
            request.UnitCode,
            request.OriginalQty,
            request.OriginalRate,
            request.WorkPackageId,
            request.CostCodeId,
            request.SortOrder,
            actorId,
            DateTimeOffset.UtcNow);

        if (updateResult.IsFailure)
        {
            return Result.Failure<BoqItemDto>(updateResult.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(item.ToDto(includeAmounts));
    }

    public async Task<Result> DeleteItemAsync(
        Guid contractId,
        Guid itemId,
        Guid actorId,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure(ForbiddenProject());
        }

        if (contract.Status != ContractStatus.Draft)
        {
            return Result.Failure(Conflict(ContractsErrorCodes.BoqLocked));
        }

        var item = await db.BoqItems
            .FirstOrDefaultAsync(b => b.Id == itemId && b.ContractId == contractId, ct)
            .ConfigureAwait(false);

        if (item is null)
        {
            return Result.Failure(NotFound(ContractsErrorCodes.BoqItemNotFound));
        }

        var hasChildren = await db.BoqItems
            .AsNoTracking()
            .AnyAsync(b => b.ContractId == contractId && b.ParentId == itemId, ct)
            .ConfigureAwait(false);

        if (hasChildren)
        {
            return Result.Failure(Conflict(ContractsErrorCodes.BoqInvalidHierarchy));
        }

        var deleteResult = item.SoftDelete(contract.Status, actorId, DateTimeOffset.UtcNow);
        if (deleteResult.IsFailure)
        {
            return deleteResult;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<bool> CanAccessProjectAsync(Guid actorId, Guid projectId, CancellationToken ct)
    {
        if (!tenantContext.HasTenant)
        {
            return false;
        }

        return await projectVisibility
            .CanAccessProjectAsync(tenantContext.Current.Value, actorId, projectId, ct)
            .ConfigureAwait(false);
    }

    private static Error ForbiddenProject() =>
        Error.Forbidden(ContractsErrorCodes.ProjectAccessDenied, ContractsErrorCodes.English(ContractsErrorCodes.ProjectAccessDenied));

    private static Error NotFound(string code) => Error.NotFound(code, ContractsErrorCodes.English(code));
    private static Error Validation(string code) => Error.Validation(code, ContractsErrorCodes.English(code));
    private static Error Conflict(string code) => Error.Conflict(code, ContractsErrorCodes.English(code));
}
