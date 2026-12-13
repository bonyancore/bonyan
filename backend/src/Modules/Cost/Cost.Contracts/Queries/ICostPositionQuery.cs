namespace Construction.Cost.Contracts.Queries;

/// <summary>
/// The money position of a project per work package at a date, in the tenant's base currency, for
/// read models in other modules. The caller enforces who may see amounts.
/// </summary>
public interface ICostPositionQuery
{
    Task<IReadOnlyList<WorkPackageCostPosition>> GetAsync(
        Guid projectId, DateOnly statusDate, CancellationToken cancellationToken = default);
}

/// <summary>
/// A null value means the input does not exist yet (no ledger entry, no approved budget, no verified
/// progress, no baseline), never zero. EAC is absent until Cost has a forecast.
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
    decimal? Spi);
