using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// The port Cost (CST-201) and Procurement (PRC-401) use to validate a cost code at write time.
/// </summary>
public interface ICostCodeDirectory
{
    /// <summary>
    /// Returns Ok when the cost code exists, is active, and is postable for the current tenant.
    /// Returns <c>core.cost_code_not_found</c>, <c>core.cost_code_inactive</c> or
    /// <c>core.cost_code_is_postable</c> otherwise.
    /// </summary>
    Task<Result<CostCodeInfo>> ValidatePostableAsync(Guid costCodeId, CancellationToken ct = default);

    /// <summary>True when the code exists, is active and is postable for the current tenant.</summary>
    Task<bool> IsPostableAsync(Guid costCodeId, CancellationToken ct = default);
}

/// <summary>The cost code facts other modules need when they post against it.</summary>
public sealed record CostCodeInfo(
    Guid Id,
    string Code,
    string? Category,
    string? DefaultUnitCode);
