namespace Construction.Cost.Contracts.Queries;

/// <summary>
/// The money position of a project per work package at a date, in the tenant's base currency, for
/// read models in other modules. The caller enforces who may see amounts.
/// </summary>
public interface ICostPositionQuery
{
    Task<ProjectCostPosition> GetAsync(
        Guid projectId, DateOnly statusDate, CancellationToken cancellationToken = default);
}

/// <summary>
/// A null value means the input does not exist yet (no ledger entry, no approved budget, no verified
/// progress, no baseline), never zero. EAC is BAC / CPI.
/// </summary>
public sealed record WorkPackageCostPosition(
    Guid WorkPackageId,
    decimal? Budget,
    decimal? Committed,
    decimal? Accrued,
    decimal? Invoiced,
    decimal? Paid,
    decimal? PlannedPercent,
    decimal? Pv,
    decimal? Ev,
    decimal? Cpi,
    decimal? Spi, decimal? Eac);

/// <summary>Project ratios come from the summed money, never from averaging the work packages.</summary>
public sealed record ProjectCostPosition(
    IReadOnlyList<WorkPackageCostPosition> WorkPackages, decimal? Cpi, decimal? Spi, decimal? Eac);
