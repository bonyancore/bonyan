using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// Used by Procurement (PRC-401 onwards) and Planning to validate materials
/// and get their validity period without touching CoreDbContext directly.
/// </summary>
public interface IMaterialCatalog
{
    /// <summary>
    /// Returns Ok when the material exists and is active for the current tenant.
    /// Returns <c>core.material_not_found</c> or <c>core.material_inactive</c> otherwise.
    /// </summary>
    Task<Result<MaterialInfo>> ValidateActiveAsync(Guid materialId, CancellationToken ct = default);

    /// <summary>Returns validity_days for the material (override wins over category).</summary>
    Task<int> GetValidityDaysAsync(Guid materialId, CancellationToken ct = default);

    Task<bool> ExistsAsync(Guid materialId, CancellationToken ct = default);

    /// <summary>Follows the permanent merge redirect: a merged id resolves to its target, any other id to itself.</summary>
    Task<Guid> ResolveAsync(Guid materialId, CancellationToken ct = default);

    /// <summary>Matches free text against material names and aliases (BR-COR-35).</summary>
    Task<IReadOnlyList<MaterialMatchCandidate>> MatchAsync(
        string text, Guid? categoryHint = null, Guid? supplierPartyId = null, CancellationToken ct = default);
}

public sealed record MaterialMatchCandidate(
    Guid MaterialId,
    string Code,
    string NameAr,
    string NameEn,
    string BaseUnitCode,
    decimal Score,
    string MatchedOn);

public sealed record MaterialInfo(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string BaseUnitCode,
    string? DefaultPurchaseUnitCode,
    Guid? DefaultCostCodeId,
    int ValidityDays);
