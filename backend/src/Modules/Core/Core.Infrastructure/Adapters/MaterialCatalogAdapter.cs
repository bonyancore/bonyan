using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class MaterialCatalogAdapter(CoreDbContext db, IServiceProvider services) : IMaterialCatalog
{
    public async Task<Result<MaterialInfo>> ValidateActiveAsync(Guid materialId, CancellationToken ct = default)
    {
        var currentId = materialId;
        MaterialRow? row = null;
        for (var hop = 0; hop < 5; hop++)
        {
            row = await LoadAsync(currentId, ct).ConfigureAwait(false);
            if (row is null || row.Material.Status != MaterialStatus.Merged || row.Material.MergedIntoId is not { } targetId)
                break;
            currentId = targetId;
        }

        if (row is null)
        {
            return Result.Failure<MaterialInfo>(Error.NotFound(
                CoreErrorCodes.MaterialNotFound, "Material not found."));
        }

        var m = row.Material;
        if (m.Status != MaterialStatus.Active)
        {
            return Result.Failure<MaterialInfo>(Error.Validation(
                CoreErrorCodes.MaterialInactive, "Material is not active."));
        }

        return Result.Success(new MaterialInfo(
            m.Id, m.Code, m.NameAr, m.NameEn, m.BaseUnitCode, m.DefaultPurchaseUnitCode,
            m.DefaultCostCodeId, m.ValidityDaysOverride ?? row.CategoryValidityDays));
    }

    /// <summary>Override wins over the category; an unknown material falls back to 7 days, as in the plan.</summary>
    public async Task<int> GetValidityDaysAsync(Guid materialId, CancellationToken ct = default)
    {
        var row = await LoadAsync(materialId, ct).ConfigureAwait(false);
        return row is null ? 7 : row.Material.ValidityDaysOverride ?? row.CategoryValidityDays;
    }

    public Task<bool> ExistsAsync(Guid materialId, CancellationToken ct = default) =>
        db.Materials.AnyAsync(m => m.Id == materialId, ct);

    public async Task<Guid> ResolveAsync(Guid materialId, CancellationToken ct = default) =>
        await db.Materials.AsNoTracking()
            .Where(m => m.Id == materialId)
            .Select(m => m.MergedIntoId)
            .SingleOrDefaultAsync(ct).ConfigureAwait(false) ?? materialId;

    public async Task<IReadOnlyList<Construction.Core.Contracts.Queries.MaterialMatchCandidate>> MatchAsync(
        string text, Guid? categoryHint = null, Guid? supplierPartyId = null, CancellationToken ct = default)
    {
        var matcher = services.GetService<IMaterialService>();
        if (matcher is null || string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<Construction.Core.Contracts.Queries.MaterialMatchCandidate>();
        }

        string? categoryCode = null;
        if (categoryHint.HasValue)
        {
            categoryCode = await db.MaterialCategories.AsNoTracking()
                .Where(c => c.Id == categoryHint.Value)
                .Select(c => c.Code)
                .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        }

        var result = await matcher.MatchAsync(
            new MatchMaterialRequest(text, categoryCode, supplierPartyId), ct).ConfigureAwait(false);
        if (!result.IsSuccess || result.Value.Candidates.Count == 0)
        {
            return Array.Empty<Construction.Core.Contracts.Queries.MaterialMatchCandidate>();
        }

        var ids = result.Value.Candidates.Select(c => c.MaterialId).ToArray();
        var lookup = await db.Materials.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(m => new { m.Id, m.Code, m.NameAr, m.NameEn, m.BaseUnitCode })
            .ToDictionaryAsync(m => m.Id, ct).ConfigureAwait(false);

        return result.Value.Candidates
            .Where(c => lookup.ContainsKey(c.MaterialId))
            .Select(c =>
            {
                var m = lookup[c.MaterialId];
                return new Construction.Core.Contracts.Queries.MaterialMatchCandidate(
                    m.Id, m.Code, m.NameAr, m.NameEn, m.BaseUnitCode,
                    c.Score, string.Join(",", c.Reasons));
            })
            .ToArray();
    }

    private async Task<MaterialRow?> LoadAsync(Guid materialId, CancellationToken ct) =>
        await db.Materials.AsNoTracking()
            .Where(m => m.Id == materialId)
            .Join(db.MaterialCategories.AsNoTracking(), m => m.CategoryId, c => c.Id,
                (m, c) => new MaterialRow(m, c.ValidityDays))
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);

    private sealed record MaterialRow(Material Material, int CategoryValidityDays);
}
