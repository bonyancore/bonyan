namespace Construction.Cost.Contracts.EarnedValue;

/// <summary>
/// What to compute: a project, an as-of date and optionally one work package.
/// The client never supplies BAC, AC or a tenant: those come from the server's own records.
/// </summary>
public sealed record EarnedValueQuery(Guid ProjectId, DateOnly StatusDate, Guid? WorkPackageId = null);

/// <summary>
/// Earned value at a status date (spec 08 BR-CST-31…35). Money fields are null when the caller may
/// not see amounts (<c>cost.budget.view_amounts</c>), and PV, SV and SPI are null while no schedule
/// baseline exists (BR-CST-31 needs the baseline curve).
/// <see cref="MissingInputs"/> names every input the calculation could not read.
/// </summary>
public sealed record EarnedValueView(
    Guid ProjectId,
    Guid? WorkPackageId,
    DateOnly StatusDate,
    string FormulaVersion,
    Guid BudgetId,
    int BudgetVersion,
    string Currency,
    decimal? Bac,
    decimal? PlannedPercent,
    decimal? ActualPercent,
    decimal? AccruedCost,
    decimal? Pv,
    decimal? Ev,
    decimal? Cv,
    decimal? Sv,
    decimal? Cpi,
    decimal? Spi,
    IReadOnlyList<string> MissingInputs);

/// <summary>One point of the S-curve: the same three figures the projection reports for that date.</summary>
public sealed record SCurvePoint(DateOnly StatusDate, decimal? Pv, decimal? Ev, decimal? Ac);

public sealed record SCurveView(
    Guid ProjectId,
    Guid? WorkPackageId,
    DateOnly From,
    DateOnly To,
    string FormulaVersion,
    IReadOnlyList<SCurvePoint> Points,
    IReadOnlyList<string> MissingInputs);

/// <summary>
/// A stored calculation (BR-CST-36): the inputs it used, its results and its formula version, so a
/// past result can be explained and rebuilt. Snapshots are append-only; nothing updates a row.
/// </summary>
public sealed record EarnedValueSnapshotDto(
    Guid Id,
    Guid ProjectId,
    Guid? WorkPackageId,
    DateOnly StatusDate,
    string FormulaVersion,
    Guid BudgetId,
    int BudgetVersion,
    Guid? BaselineId,
    int? BaselineVersion,
    decimal? Bac,
    decimal? PlannedPercent,
    Guid? ProgressRecordId,
    int? ProgressVersion,
    decimal? ActualPercent,
    decimal? AccruedCost,
    decimal? Pv,
    decimal? Ev,
    decimal? Cv,
    decimal? Sv,
    decimal? Cpi,
    decimal? Spi,
    DateTimeOffset CreatedAt);
