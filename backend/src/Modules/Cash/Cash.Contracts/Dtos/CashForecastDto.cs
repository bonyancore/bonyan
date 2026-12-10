namespace Construction.Cash.Contracts.Dtos;

/// <summary>13-week rolling cash forecast view (Spec 10 §3).</summary>
public sealed record CashForecastView(
    Guid ProjectId,
    DateOnly StartWeek,
    int Weeks,
    IReadOnlyList<WeeklyCashPosition> Positions,
    decimal LowestBalance,
    int DeficitWeeks,
    DateOnly GeneratedAt);

/// <summary>One week in the 13-week cash forecast.</summary>
public sealed record WeeklyCashPosition(
    int WeekNumber,
    DateOnly WeekStarting,
    decimal OpeningBalance,
    decimal ExpectedInflows,
    decimal ExpectedOutflows,
    decimal ClosingBalance,
    /// <summary>0.0–1.0: probability of a cash shortfall this week (Spec 10 §3).</summary>
    decimal ShortfallProbability,
    /// <summary>Shortfall = closing_balance &lt; floor_amount (Notion: even if positive).</summary>
    bool IsShortfall);

/// <summary>Consolidated forecast across multiple projects.</summary>
public sealed record ConsolidatedForecastView(
    IReadOnlyList<Guid> ProjectIds,
    DateOnly StartWeek,
    int Weeks,
    IReadOnlyList<WeeklyCashPosition> Positions,
    decimal LowestBalance,
    int DeficitWeeks);
