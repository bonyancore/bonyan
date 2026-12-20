using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class ContractService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IProjectDirectory projectDirectory,
    IPartyDirectory partyDirectory,
    IProjectVisibilityService projectVisibility,
    IContractsNumberGateway numberGateway,
    TimeProvider? timeProvider = null) : IContractService
{
    private DateTimeOffset Now => (timeProvider ?? TimeProvider.System).GetUtcNow();
    public async Task<Result<IReadOnlyList<ContractSummaryDto>>> ListAsync(
        Guid actorId,
        Guid? projectId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<ContractSummaryDto>>(
                Error.Unauthorized("contracts.tenant_required", "Tenant context is required."));
        }

        var visibility = await projectVisibility
            .GetVisibilityAsync(tenantContext.Current.Value, actorId, ct)
            .ConfigureAwait(false);

        if (projectId.HasValue && !visibility.CanAccess(projectId.Value))
        {
            return Result.Success<IReadOnlyList<ContractSummaryDto>>(Array.Empty<ContractSummaryDto>());
        }

        IQueryable<ClientContract> query = db.Contracts.AsNoTracking();

        if (!visibility.ViewAll)
        {
            if (visibility.VisibleProjectIds.Count == 0)
            {
                return Result.Success<IReadOnlyList<ContractSummaryDto>>(Array.Empty<ContractSummaryDto>());
            }

            var allowedIds = visibility.VisibleProjectIds;
            query = query.Where(c => allowedIds.Contains(c.ProjectId));
        }

        if (projectId.HasValue)
        {
            query = query.Where(c => c.ProjectId == projectId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!ContractEnumExtensions.TryParseContractStatus(status, out var parsedStatus))
            {
                return Result.Failure<IReadOnlyList<ContractSummaryDto>>(
                    Error.Validation(ContractsErrorCodes.HeaderInvalid, ContractsErrorCodes.English(ContractsErrorCodes.HeaderInvalid)));
            }

            query = query.Where(c => c.Status == parsedStatus);
        }

        var list = await query
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<ContractSummaryDto>>(
            list.Select(c => c.ToSummaryDto(includeAmounts)).ToList());
    }

    public async Task<Result<ContractDetailDto>> GetAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        return Result.Success(contract.ToDetailDto(includeAmounts));
    }

    public async Task<Result<IReadOnlyList<ContractVersionDto>>> ListVersionsAsync(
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
            return Result.Failure<IReadOnlyList<ContractVersionDto>>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<IReadOnlyList<ContractVersionDto>>(ForbiddenProject());
        }

        var versions = await db.ContractVersions
            .AsNoTracking()
            .Where(v => v.ContractId == contractId)
            .OrderBy(v => v.Version)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<ContractVersionDto>>(
            versions.Select(v => v.ToDto(includeAmounts)).ToList());
    }

    public async Task<Result<ContractDetailDto>> CreateAsync(
        Guid actorId,
        CreateContractRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ContractDetailDto>(
                Error.Unauthorized("contracts.tenant_required", "Tenant context is required."));
        }

        if (!await CanAccessProjectAsync(actorId, request.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        if (!ContractEnumExtensions.TryParseContractType(request.ContractType, out var contractType)
            || !contractType.IsSupportedInR1())
        {
            return Result.Failure<ContractDetailDto>(Validation(ContractsErrorCodes.ContractTypeUnsupported));
        }

        var projectResult = await projectDirectory.ValidateActiveAsync(request.ProjectId, ct).ConfigureAwait(false);
        if (projectResult.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ProjectNotFound));
        }

        if (!string.Equals(projectResult.Value.ContractCurrency, request.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<ContractDetailDto>(Validation(ContractsErrorCodes.CurrencyMismatch));
        }

        var partyResult = await partyDirectory.ValidateActiveAsync(request.ClientPartyId, "client", ct).ConfigureAwait(false);
        if (partyResult.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ClientPartyNotFound));
        }

        var hasOpenDraft = await db.Contracts
            .AsNoTracking()
            .AnyAsync(c => c.ProjectId == request.ProjectId && c.Status == ContractStatus.Draft, ct)
            .ConfigureAwait(false);

        if (hasOpenDraft)
        {
            return Result.Failure<ContractDetailDto>(Conflict(ContractsErrorCodes.ProjectHasOpenDraft));
        }

        var now = Now;
        var contractId = Guid.CreateVersion7();

        if (db.Database.IsRelational())
        {
            var ownsTransaction = db.Database.CurrentTransaction is null;
            IDbContextTransaction? tx = ownsTransaction
                ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
                : db.Database.CurrentTransaction;

            try
            {
                var connection = db.Database.GetDbConnection();
                var dbTx = tx!.GetDbTransaction();
                var contractNumber = await numberGateway
                    .AllocateContractNumberAsync(connection, dbTx, contractId, ct)
                    .ConfigureAwait(false);

                var createResult = ClientContract.CreateDraft(
                    tenantContext.Current,
                    request.ProjectId,
                    contractNumber,
                    request.ClientPartyId,
                    request.Title,
                    contractType,
                    request.Currency,
                    request.Version,
                    request.ExternalRef,
                    actorId,
                    now,
                    explicitId: contractId);

                if (createResult.IsFailure)
                {
                    if (ownsTransaction && tx is not null)
                    {
                        await tx.RollbackAsync(ct).ConfigureAwait(false);
                    }

                    return Result.Failure<ContractDetailDto>(createResult.Error);
                }

                db.Contracts.Add(createResult.Value);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                if (ownsTransaction && tx is not null)
                {
                    await tx.CommitAsync(ct).ConfigureAwait(false);
                }

                return Result.Success(createResult.Value.ToDetailDto(includeAmounts));
            }
            catch
            {
                if (ownsTransaction && tx is not null)
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                }

                throw;
            }
            finally
            {
                if (ownsTransaction && tx is not null)
                {
                    await tx.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        else
        {
            // Non-relational InMemory provider used only in unit/service tests.
            var seq = await db.Contracts.AsNoTracking().CountAsync(ct).ConfigureAwait(false) + 1;
            var contractNumber = $"CT-{seq:0000}";
            var createResult = ClientContract.CreateDraft(
                tenantContext.Current,
                request.ProjectId,
                contractNumber,
                request.ClientPartyId,
                request.Title,
                contractType,
                request.Currency,
                request.Version,
                request.ExternalRef,
                actorId,
                now,
                explicitId: contractId);

            if (createResult.IsFailure)
            {
                return Result.Failure<ContractDetailDto>(createResult.Error);
            }

            db.Contracts.Add(createResult.Value);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(createResult.Value.ToDetailDto(includeAmounts));
        }
    }

    public async Task<Result<ContractDetailDto>> UpdateHeaderAsync(
        Guid contractId,
        Guid actorId,
        UpdateContractHeaderRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        var result = contract.UpdateHeader(request.Title, request.ExternalRef, actorId, Now);
        if (result.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(result.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(contract.ToDetailDto(includeAmounts));
    }

    public async Task<Result<ContractVersionDto>> UpdateVersionAsync(
        Guid contractId,
        Guid versionId,
        Guid actorId,
        UpdateContractVersionRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractVersionDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractVersionDto>(ForbiddenProject());
        }

        var result = contract.UpdateDraftVersion(versionId, request, actorId, Now);
        if (result.IsFailure)
        {
            return Result.Failure<ContractVersionDto>(result.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var updated = contract.Versions.First(v => v.Id == versionId);
        return Result.Success(updated.ToDto(includeAmounts));
    }

    public async Task<Result<ContractDetailDto>> SignAsync(
        Guid contractId,
        Guid actorId,
        SignContractRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        var activeBoqItems = await db.BoqItems
            .AsNoTracking()
            .Where(b => b.ContractId == contractId && b.Kind != BoqItemKind.Group)
            .Select(b => b.OriginalAmount)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var boqTotal = activeBoqItems.Sum();
        var hasActiveLineItems = activeBoqItems.Count > 0;
        var now = Now;
        var signedDate = request?.SignedDate ?? DateOnly.FromDateTime(now.UtcDateTime);

        var signResult = contract.Sign(
            signedDate,
            boqTotal,
            hasActiveLineItems,
            request?.BoqMismatchAcknowledged ?? false,
            request?.BoqMismatchReason,
            actorId,
            now);

        if (signResult.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(signResult.Error);
        }

        var outboxWriter = new EfOutboxWriter(db, tenantContext);
        outboxWriter.Publish(signResult.Value, projectId: contract.ProjectId, actorId: actorId);

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(contract.ToDetailDto(includeAmounts));
    }

    public async Task<Result<ContractDetailDto>> SignAmendmentAsync(
        Guid contractId,
        Guid versionId,
        Guid actorId,
        SignContractRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        var now = Now;
        var signedDate = request?.SignedDate ?? DateOnly.FromDateTime(now.UtcDateTime);

        var result = contract.SignAmendment(versionId, signedDate, actorId, now);
        if (result.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(result.Error);
        }

        if (db.Database.IsRelational())
        {
            var ownsTx = db.Database.CurrentTransaction is null;
            var tx = ownsTx
                ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
                : null;
            try
            {
                // Flush superseded version(s) (is_current = false) before marking the new version
                // is_current = true so PostgreSQL's non-deferrable partial unique index
                // uq_contract_versions_one_current cannot be violated by EF Core UPDATE batch ordering.
                var signedVersionEntry = db.Entry(result.Value);
                signedVersionEntry.Property(v => v.IsCurrent).CurrentValue = false;

                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                signedVersionEntry.Property(v => v.IsCurrent).CurrentValue = true;

                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                if (tx is not null)
                {
                    await tx.CommitAsync(ct).ConfigureAwait(false);
                }
            }
            catch
            {
                if (tx is not null)
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                }
                throw;
            }
            finally
            {
                if (tx is not null)
                {
                    await tx.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        else
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(contract.ToDetailDto(includeAmounts));
    }

    public async Task<Result<ContractDetailDto>> StartAmendmentAsync(
        Guid contractId,
        Guid actorId,
        StartAmendmentRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        var amendResult = contract.StartAmendment(
            request?.ChangeReason ?? string.Empty,
            request?.FromVersionId,
            actorId,
            Now);

        if (amendResult.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(amendResult.Error);
        }

        db.ContractVersions.Add(amendResult.Value);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(contract.ToDetailDto(includeAmounts));
    }

    public async Task<Result<ContractDetailDto>> ActivateAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        return await TransitionAsync(contractId, actorId, includeAmounts, c => c.Activate(actorId, Now), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ContractDetailDto>> StartAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        return await TransitionAsync(contractId, actorId, includeAmounts, c => c.Start(actorId, Now), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ContractDetailDto>> ResumeAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        return await TransitionAsync(contractId, actorId, includeAmounts, c => c.Resume(actorId, Now), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ContractDetailDto>> SuspendAsync(
        Guid contractId,
        Guid actorId,
        ContractActionRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        return await TransitionAsync(contractId, actorId, includeAmounts, c => c.Suspend(actorId, Now), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ContractDetailDto>> CompleteAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        return await TransitionAsync(contractId, actorId, includeAmounts, c => c.Complete(actorId, Now), ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ContractDetailDto>> TerminateAsync(
        Guid contractId,
        Guid actorId,
        ContractActionRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        return await TransitionAsync(
                contractId,
                actorId,
                includeAmounts,
                c => c.Terminate(request?.Reason, actorId, Now),
                ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ContractDetailDto>> CloseAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        return await TransitionAsync(contractId, actorId, includeAmounts, c => c.Close(today, actorId, Now), ct)
            .ConfigureAwait(false);
    }

    private async Task<Result<ContractDetailDto>> TransitionAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        Func<ClientContract, Result> action,
        CancellationToken ct)
    {
        var contract = await db.Contracts
            .Include(c => c.Versions)
                .ThenInclude(v => v.RetentionReleaseRules)
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ContractDetailDto>(NotFound(ContractsErrorCodes.ContractNotFound));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ContractDetailDto>(ForbiddenProject());
        }

        var result = action(contract);
        if (result.IsFailure)
        {
            return Result.Failure<ContractDetailDto>(result.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(contract.ToDetailDto(includeAmounts));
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
