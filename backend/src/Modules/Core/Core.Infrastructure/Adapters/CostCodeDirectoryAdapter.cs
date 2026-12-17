using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Telemetry;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class CostCodeDirectoryAdapter(CoreDbContext db) : ICostCodeDirectory
{
    public async Task<Result<CostCodeInfo>> ValidatePostableAsync(
        Guid costCodeId,
        CancellationToken ct = default)
    {
        if (costCodeId == Guid.Empty)
        {
            return Result.Failure<CostCodeInfo>(Error.Validation(
                "core.cost_code_id_invalid", "Cost code ID cannot be empty."));
        }

        var costCode = await db.CostCodes
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == costCodeId, ct)
            .ConfigureAwait(false);

        if (costCode is null)
        {
            CostCodeMetrics.CostCodeDirectoryRejections.Add(
                1,
                new KeyValuePair<string, object?>("outcome", "not_found"));
            return Result.Failure<CostCodeInfo>(Error.NotFound(
                CoreErrorCodes.CostCodeNotFound, "Cost code not found."));
        }

        if (!costCode.IsActive)
        {
            CostCodeMetrics.CostCodeDirectoryRejections.Add(
                1,
                new KeyValuePair<string, object?>("outcome", "inactive"));
            return Result.Failure<CostCodeInfo>(Error.Validation(
                CoreErrorCodes.CostCodeInactive, "Cost code is inactive."));
        }

        if (!costCode.IsPostable)
        {
            CostCodeMetrics.CostCodeDirectoryRejections.Add(
                1,
                new KeyValuePair<string, object?>("outcome", "not_postable"));
            return Result.Failure<CostCodeInfo>(Error.Validation(
                CoreErrorCodes.CostCodeIsPostable, "Cost code is not postable."));
        }

        return Result.Success(new CostCodeInfo(
            costCode.Id,
            costCode.Code,
            costCode.Category,
            costCode.DefaultUnitCode));
    }

    public async Task<bool> IsPostableAsync(Guid costCodeId, CancellationToken ct = default)
    {
        if (costCodeId == Guid.Empty)
        {
            return false;
        }

        return await db.CostCodes
            .AnyAsync(c => c.Id == costCodeId && c.IsActive && c.IsPostable, ct)
            .ConfigureAwait(false);
    }

    public async Task<CostCodeInfo?> GetAsync(Guid costCodeId, CancellationToken ct = default)
    {
        if (costCodeId == Guid.Empty) return null;
        return await db.CostCodes
            .AsNoTracking()
            .Where(c => c.Id == costCodeId)
            .Select(c => new CostCodeInfo(c.Id, c.Code, c.Category, c.DefaultUnitCode))
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<CostCodeInfo?> ResolveAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var normalized = code.Trim().ToUpperInvariant();
        return await db.CostCodes
            .AsNoTracking()
            .Where(c => c.Code == normalized)
            .Select(c => new CostCodeInfo(c.Id, c.Code, c.Category, c.DefaultUnitCode))
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<bool> AllowedForWorkPackageAsync(Guid workPackageId, Guid costCodeId, CancellationToken ct = default)
    {
        if (workPackageId == Guid.Empty || costCodeId == Guid.Empty) return false;

        var wp = await db.WorkPackages
            .AsNoTracking()
            .Where(w => w.Id == workPackageId)
            .Select(w => new { w.TradeId })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        if (wp is null) return false;

        var costCode = await db.CostCodes
            .AsNoTracking()
            .Where(c => c.Id == costCodeId && c.IsActive && c.IsPostable)
            .Select(c => new { c.TradeId })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        if (costCode is null) return false;

        var hasLinks = await db.WorkPackageCostCodes
            .AnyAsync(l => l.WorkPackageId == workPackageId, ct)
            .ConfigureAwait(false);

        if (hasLinks)
        {
            return await db.WorkPackageCostCodes
                .AnyAsync(l => l.WorkPackageId == workPackageId && l.CostCodeId == costCodeId, ct)
                .ConfigureAwait(false);
        }

        return costCode.TradeId is null || costCode.TradeId == wp.TradeId;
    }
}
