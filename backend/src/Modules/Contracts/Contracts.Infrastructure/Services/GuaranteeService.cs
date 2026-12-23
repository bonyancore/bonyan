using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Contracts.Infrastructure.Services;

public sealed class GuaranteeService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IProjectVisibilityService projectVisibility,
    IPartyDirectory partyDirectory,
    IContractsPlatformGateway platformGateway,
    TimeProvider timeProvider,
    ISystemTaskGateway? systemTasks = null) : IGuaranteeService
{
    public async Task<Result<GuaranteeDto>> GetAsync(
        Guid id,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeDto>(TenantRequiredError());
        }

        var guarantee = await db.Guarantees
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, ct)
            .ConfigureAwait(false);

        if (guarantee is null)
        {
            return Result.Failure<GuaranteeDto>(NotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(guarantee.ProjectId))
        {
            return Result.Failure<GuaranteeDto>(ProjectAccessDeniedError());
        }

        return Result.Success(guarantee.ToDto(includeAmounts));
    }

    public async Task<Result<GuaranteeListResponse>> ListAsync(
        Guid actorId,
        Guid? contractId,
        string? status,
        string? guaranteeType,
        DateOnly? expiryDateLte,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeListResponse>(TenantRequiredError());
        }

        var query = db.Guarantees.AsNoTracking().AsQueryable();

        if (contractId.HasValue)
        {
            query = query.Where(g => g.ContractId == contractId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!ContractEnumExtensions.TryParseGuaranteeStatus(status, out var parsedStatus))
            {
                return Result.Failure<GuaranteeListResponse>(Error.Validation(
                    ContractsErrorCodes.HeaderInvalid,
                    $"Unsupported guarantee status '{status}'."));
            }

            query = query.Where(g => g.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(guaranteeType))
        {
            if (!ContractEnumExtensions.TryParseGuaranteeType(guaranteeType, out var parsedType))
            {
                return Result.Failure<GuaranteeListResponse>(Error.Validation(
                    ContractsErrorCodes.HeaderInvalid,
                    $"Unsupported guarantee type '{guaranteeType}'."));
            }

            query = query.Where(g => g.GuaranteeType == parsedType);
        }

        if (expiryDateLte.HasValue)
        {
            query = query.Where(g => g.ExpiryDate <= expiryDateLte.Value);
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        var rows = await query
            .OrderBy(g => g.ExpiryDate)
            .ThenBy(g => g.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var visible = rows
            .Where(g => vis.CanAccess(g.ProjectId))
            .Select(g => g.ToDto(includeAmounts))
            .ToArray();

        return Result.Success(new GuaranteeListResponse(visible));
    }

    public async Task<Result<GuaranteeDto>> CreateAsync(
        Guid actorId,
        CreateGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeDto>(TenantRequiredError());
        }

        if (!ContractEnumExtensions.TryParseGuaranteeType(request.GuaranteeType, out var guaranteeType))
        {
            return Result.Failure<GuaranteeDto>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                $"Unsupported guarantee type '{request.GuaranteeType}'."));
        }

        var contract = await db.Contracts
            .AsNoTracking()
            .Include(c => c.Versions)
            .FirstOrDefaultAsync(c => c.Id == request.ContractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<GuaranteeDto>(Error.NotFound(
                ContractsErrorCodes.ContractNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound)));
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(contract.ProjectId))
        {
            return Result.Failure<GuaranteeDto>(ProjectAccessDeniedError());
        }

        var partyCheck = await partyDirectory.ValidateActiveAsync(request.BankPartyId, null, ct).ConfigureAwait(false);
        if (partyCheck.IsFailure)
        {
            return Result.Failure<GuaranteeDto>(partyCheck.Error);
        }

        var guaranteeId = Guid.NewGuid();
        var now = timeProvider.GetUtcNow();
        var isRelational = db.Database.IsRelational();
        await using var tx = isRelational
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        var dbConn = isRelational ? db.Database.GetDbConnection() : null!;
        var dbTx = isRelational ? tx!.GetDbTransaction() : null!;

        var guaranteeNumber = isRelational
            ? await platformGateway.AllocateDocumentNumberAsync(
                dbConn,
                dbTx,
                ContractsNumberSeriesCodes.Guarantee,
                "contracts.guarantee",
                guaranteeId,
                contract.ProjectId,
                ct).ConfigureAwait(false)
            : $"GL-{guaranteeId.ToString("N")[..6].ToUpperInvariant()}";

        var createRes = Guarantee.Create(
            tenantContext.Current,
            contract.Id,
            contract.ProjectId,
            guaranteeNumber,
            guaranteeType,
            request.BankPartyId,
            request.BankRef,
            request.Amount,
            contract.Currency,
            request.IssueDate,
            request.ExpiryDate,
            request.ReducesWithAdvance,
            request.FileId,
            actorId,
            now,
            guaranteeId);

        if (createRes.IsFailure)
        {
            return Result.Failure<GuaranteeDto>(createRes.Error);
        }

        var guarantee = createRes.Value;
        if (guarantee.ReducesWithAdvance)
        {
            var (advanceOutstanding, advanceReceived) = await ComputeRelease1AdvanceTotalsAsync(db, contract, ct)
                .ConfigureAwait(false);
            guarantee.ApplyAdvanceReduction(advanceOutstanding, advanceReceived, actorId, now);
        }

        db.Guarantees.Add(guarantee);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        if (tx is not null)
        {
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(guarantee.ToDto(includeAmounts));
    }

    public async Task<Result<GuaranteeDto>> UpdateAsync(
        Guid id,
        Guid actorId,
        uint expectedRowVersion,
        UpdateGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeDto>(TenantRequiredError());
        }

        var guarantee = await db.Guarantees
            .FirstOrDefaultAsync(g => g.Id == id, ct)
            .ConfigureAwait(false);

        if (guarantee is null)
        {
            return Result.Failure<GuaranteeDto>(NotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(guarantee.ProjectId))
        {
            return Result.Failure<GuaranteeDto>(ProjectAccessDeniedError());
        }

        if (guarantee.RowVersion != expectedRowVersion)
        {
            return Result.Failure<GuaranteeDto>(Error.PreconditionFailed(
                "contracts.etag_mismatch",
                "The resource has been modified by another request."));
        }

        if (request.BankPartyId.HasValue && request.BankPartyId.Value != guarantee.BankPartyId)
        {
            var partyCheck = await partyDirectory.ValidateActiveAsync(request.BankPartyId.Value, null, ct).ConfigureAwait(false);
            if (partyCheck.IsFailure)
            {
                return Result.Failure<GuaranteeDto>(partyCheck.Error);
            }
        }

        var now = timeProvider.GetUtcNow();
        var updateRes = guarantee.UpdateDetails(
            request.BankPartyId,
            request.BankRef,
            request.Amount,
            request.IssueDate,
            request.ExpiryDate,
            request.ReducesWithAdvance,
            request.FileId,
            actorId,
            now);

        if (updateRes.IsFailure)
        {
            return Result.Failure<GuaranteeDto>(updateRes.Error);
        }

        if (guarantee.ReducesWithAdvance)
        {
            var contract = await db.Contracts
                .AsNoTracking()
                .Include(c => c.Versions)
                .FirstOrDefaultAsync(c => c.Id == guarantee.ContractId, ct)
                .ConfigureAwait(false);
            if (contract is not null)
            {
                var (advanceOutstanding, advanceReceived) = await ComputeRelease1AdvanceTotalsAsync(db, contract, ct)
                    .ConfigureAwait(false);
                guarantee.ApplyAdvanceReduction(advanceOutstanding, advanceReceived, actorId, now);
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(guarantee.ToDto(includeAmounts));
    }

    public async Task<Result<GuaranteeDto>> RenewAsync(
        Guid id,
        Guid actorId,
        RenewGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeDto>(TenantRequiredError());
        }

        var guarantee = await db.Guarantees
            .FirstOrDefaultAsync(g => g.Id == id, ct)
            .ConfigureAwait(false);

        if (guarantee is null)
        {
            return Result.Failure<GuaranteeDto>(NotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(guarantee.ProjectId))
        {
            return Result.Failure<GuaranteeDto>(ProjectAccessDeniedError());
        }

        var newId = Guid.NewGuid();
        var now = timeProvider.GetUtcNow();
        var isRelational = db.Database.IsRelational();
        await using var tx = isRelational
            ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        var dbConn = isRelational ? db.Database.GetDbConnection() : null!;
        var dbTx = isRelational ? tx!.GetDbTransaction() : null!;

        var newNumber = isRelational
            ? await platformGateway.AllocateDocumentNumberAsync(
                dbConn,
                dbTx,
                ContractsNumberSeriesCodes.Guarantee,
                "contracts.guarantee",
                newId,
                guarantee.ProjectId,
                ct).ConfigureAwait(false)
            : $"GL-{newId.ToString("N")[..6].ToUpperInvariant()}";

        var renewRes = guarantee.Renew(
            newNumber,
            request.NewExpiryDate,
            request.NewAmount,
            request.NewBankRef,
            request.FileId,
            request.Note,
            actorId,
            now,
            newId);

        if (renewRes.IsFailure)
        {
            return Result.Failure<GuaranteeDto>(renewRes.Error);
        }

        var renewed = renewRes.Value;
        if (renewed.ReducesWithAdvance)
        {
            var contract = await db.Contracts
                .AsNoTracking()
                .Include(c => c.Versions)
                .FirstOrDefaultAsync(c => c.Id == guarantee.ContractId, ct)
                .ConfigureAwait(false);
            if (contract is not null)
            {
                var (advanceOutstanding, advanceReceived) = await ComputeRelease1AdvanceTotalsAsync(db, contract, ct)
                    .ConfigureAwait(false);
                renewed.ApplyAdvanceReduction(advanceOutstanding, advanceReceived, actorId, now);
            }
        }

        db.Guarantees.Add(renewed);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        if (tx is not null)
        {
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        await ResolveExpiringTaskAsync(
            guarantee.Id, guarantee.ExpiryDate, actorId, "Guarantee renewed.", ct).ConfigureAwait(false);

        return Result.Success(renewed.ToDto(includeAmounts));
    }

    public async Task<Result<GuaranteeDto>> ReleaseAsync(
        Guid id,
        Guid actorId,
        ReleaseGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeDto>(TenantRequiredError());
        }

        var guarantee = await db.Guarantees
            .FirstOrDefaultAsync(g => g.Id == id, ct)
            .ConfigureAwait(false);

        if (guarantee is null)
        {
            return Result.Failure<GuaranteeDto>(NotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(guarantee.ProjectId))
        {
            return Result.Failure<GuaranteeDto>(ProjectAccessDeniedError());
        }

        var releaseRes = guarantee.Release(
            request.ReleaseDate,
            request.FileId,
            request.Reason,
            actorId,
            timeProvider.GetUtcNow());

        if (releaseRes.IsFailure)
        {
            return Result.Failure<GuaranteeDto>(releaseRes.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await ResolveExpiringTaskAsync(
            guarantee.Id, guarantee.ExpiryDate, actorId, "Guarantee released.", ct).ConfigureAwait(false);
        return Result.Success(guarantee.ToDto(includeAmounts));
    }

    public async Task<Result<GuaranteeDto>> CallAsync(
        Guid id,
        Guid actorId,
        CallGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<GuaranteeDto>(TenantRequiredError());
        }

        var guarantee = await db.Guarantees
            .FirstOrDefaultAsync(g => g.Id == id, ct)
            .ConfigureAwait(false);

        if (guarantee is null)
        {
            return Result.Failure<GuaranteeDto>(NotFoundError());
        }

        var vis = await projectVisibility.GetVisibilityAsync(tenantContext.Current.Value, actorId, ct).ConfigureAwait(false);
        if (!vis.CanAccess(guarantee.ProjectId))
        {
            return Result.Failure<GuaranteeDto>(ProjectAccessDeniedError());
        }

        var callRes = guarantee.Call(
            request.Reason,
            request.FileId,
            actorId,
            timeProvider.GetUtcNow());

        if (callRes.IsFailure)
        {
            return Result.Failure<GuaranteeDto>(callRes.Error);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await ResolveExpiringTaskAsync(
            guarantee.Id, guarantee.ExpiryDate, actorId, "Guarantee called.", ct).ConfigureAwait(false);
        return Result.Success(guarantee.ToDto(includeAmounts));
    }

    private async Task ResolveExpiringTaskAsync(
        Guid guaranteeId,
        DateOnly expiryDate,
        Guid actorId,
        string note,
        CancellationToken ct)
    {
        if (systemTasks is null || !tenantContext.HasTenant)
        {
            return;
        }

        await systemTasks.ResolveSystemTaskAsync(
            tenantContext.Current.Value,
            $"guarantee.expiring:{guaranteeId}:{expiryDate:yyyy-MM-dd}",
            note,
            actorId,
            ct).ConfigureAwait(false);
    }

    public async Task<uint?> GetRowVersionAsync(Guid id, CancellationToken ct = default) =>
        await db.Guarantees
            .AsNoTracking()
            .Where(g => g.Id == id)
            .Select(g => (uint?)g.RowVersion)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

    /// <summary>
    /// Release-1 compatibility derivation until <c>contracts.advance_ledger</c> (Spec 09 §4.22) is implemented:
    /// reuses CON-103's <c>ContractValue * AdvancePct / 100</c> and certified advance recoveries.
    /// </summary>
    internal static async Task<(decimal AdvanceOutstanding, decimal AdvanceReceived)> ComputeRelease1AdvanceTotalsAsync(
        ContractsDbContext db,
        ClientContract contract,
        CancellationToken ct)
    {
        var version = contract.Versions.FirstOrDefault(v => v.IsCurrent)
            ?? contract.Versions.OrderByDescending(v => v.Version).FirstOrDefault();

        if (version is null)
        {
            return (0m, 0m);
        }

        var initialAdvance = Math.Round(
            version.ContractValue * (version.AdvancePct / 100m),
            4,
            MidpointRounding.AwayFromZero);

        var recoveredToDate = await db.Certificates
            .AsNoTracking()
            .Where(c => c.ContractId == contract.Id)
            .SumAsync(c => c.CertifiedAdvanceRecovery, ct)
            .ConfigureAwait(false);

        var advanceOutstanding = Math.Max(0m, Math.Round(initialAdvance - recoveredToDate, 4, MidpointRounding.AwayFromZero));
        return (advanceOutstanding, initialAdvance);
    }

    internal static async Task UpdateReducingGuaranteesOnCertificationAsync(
        ContractsDbContext db,
        Guid contractId,
        decimal advanceOutstanding,
        decimal advanceReceived,
        Guid actorId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (advanceReceived <= 0m)
        {
            return;
        }

        var guarantees = await db.Guarantees
            .Where(g => g.ContractId == contractId
                        && g.ReducesWithAdvance
                        && (g.Status == GuaranteeStatus.Active || g.Status == GuaranteeStatus.Expiring))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        foreach (var guarantee in guarantees)
        {
            guarantee.ApplyAdvanceReduction(advanceOutstanding, advanceReceived, actorId, now);
        }
    }

    private static Error TenantRequiredError() =>
        Error.Unauthorized("contracts.tenant_required", "Tenant context is required.");

    private static Error NotFoundError() =>
        Error.NotFound(ContractsErrorCodes.GuaranteeNotFound, ContractsErrorCodes.English(ContractsErrorCodes.GuaranteeNotFound));

    private static Error ProjectAccessDeniedError() =>
        Error.Forbidden(ContractsErrorCodes.ProjectAccessDenied, ContractsErrorCodes.English(ContractsErrorCodes.ProjectAccessDenied));
}
