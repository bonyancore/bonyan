namespace Construction.Cost.Contracts.Dtos;

/// <summary>
/// Financial position of one work package or cost code (Phase 6 Task 6.2). Every amount is a
/// backend read-model value in the tenant base currency; null means the input does not exist yet.
/// </summary>
public sealed record CostFinancialRowDto(
    Guid Id,
    decimal? Budget,
    decimal? Committed,
    decimal? Accrued,
    decimal? Invoiced,
    decimal? Paid,
    decimal? OpenCommitment,
    decimal? AccruedNotPaid,
    decimal? PlannedPercent,
    decimal? Pv,
    decimal? Ev,
    decimal? Eac,
    decimal? CostVariance,
    decimal? ForecastVariance,
    decimal? Cpi,
    decimal? Spi,
    IReadOnlyList<CostFinancialSourceDto> Sources);

/// <summary>One source record summed into a work package or cost code measure.</summary>
public sealed record CostFinancialSourceDto(
    string SourceType,
    Guid SourceId,
    string Measure,
    decimal AmountBase,
    int EntryCount,
    DateOnly LatestPostingDate);

public sealed record CostFinancialsView(
    Guid ProjectId,
    DateOnly AsOf,
    string Currency,
    string GroupBy,
    IReadOnlyList<CostFinancialRowDto> Rows);
