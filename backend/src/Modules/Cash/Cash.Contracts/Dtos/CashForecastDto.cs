namespace Construction.Cash.Contracts.Dtos;

/// <summary>13-week rolling cash forecast view (Spec 10 §3, BR-CSH-05/06).</summary>
public sealed record CashForecastView(
    Guid ProjectId,
    DateOnly StartWeek,
    int Weeks,
    IReadOnlyList<WeeklyCashPosition> Positions,
    decimal LowestBalance,
    int DeficitWeeks,
    DateOnly GeneratedAt,
    decimal OpeningBalance,
    string OpeningBalanceSource,
    IReadOnlyList<string> Warnings,
    decimal ConservativeMinBalance,
    DateOnly? ConservativeFirstShortfallWeek,
    decimal? ConservativeDeficitAmount);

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
    bool IsShortfall,
    /// <summary>BR-CSH-05: closing balance when medium/low-confidence inflows are deferred 14 days.</summary>
    decimal ConservativeClosingBalance,
    bool IsConservativeShortfall);

/// <summary>Consolidated forecast across multiple projects.</summary>
public sealed record ConsolidatedForecastView(
    IReadOnlyList<Guid> ProjectIds,
    DateOnly StartWeek,
    int Weeks,
    IReadOnlyList<WeeklyCashPosition> Positions,
    decimal LowestBalance,
    int DeficitWeeks,
    decimal OpeningBalance,
    string OpeningBalanceSource,
    IReadOnlyList<string> Warnings,
    decimal ConservativeMinBalance,
    DateOnly? ConservativeFirstShortfallWeek,
    decimal? ConservativeDeficitAmount);

/// <summary>BR-CSH-06: forecast settings for a project.</summary>
public sealed record ForecastSettingsDto(
    Guid ProjectId,
    decimal OpeningBalanceAmount,
    bool Configured);

/// <summary>BR-CSH-06: set the opening balance used in week 1 of the project forecast.</summary>
public sealed record UpdateForecastSettingsRequest(decimal OpeningBalanceAmount);
