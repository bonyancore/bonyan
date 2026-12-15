namespace Construction.Reporting.Contracts.Dtos;

/// <summary>
/// Weekly history for the dashboard KPI sparklines. Each series is aligned with
/// <see cref="AsOfDates"/>; an empty series means the source has no history yet.
/// Money series are empty when the caller may not see cost figures.
/// </summary>
public sealed record KpiTrendsDto(
    Guid ProjectId,
    IReadOnlyList<DateOnly> AsOfDates,
    KpiTrendSeriesDto Series);

public sealed record KpiTrendSeriesDto(
    IReadOnlyList<decimal> Committed,
    IReadOnlyList<decimal> Paid,
    IReadOnlyList<decimal> CashBalance,
    IReadOnlyList<int> Approvals);
