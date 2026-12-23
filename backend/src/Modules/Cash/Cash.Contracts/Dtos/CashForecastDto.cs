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
    decimal? ConservativeDeficitAmount,
    /// <summary>CSH-202: timestamp of the latest successful refresh represented by this metadata.</summary>
    DateTimeOffset? LastRefreshedAt = null,
    /// <summary>CSH-202: per-project sequence of the latest successful forecast snapshot.</summary>
    long? InputVersion = null,
    /// <summary>CSH-202: deterministic SHA-256 fingerprint of the inputs used for the snapshot.</summary>
    string? InputFingerprint = null,
    /// <summary>CSH-202: Dirty version consumed by that refresh, separate from InputVersion.</summary>
    long? ConsumedDirtyVersion = null);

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
    bool IsConservativeShortfall,
    /// <summary>CSH-202: the receivable inflows that make up ExpectedInflows for this week.</summary>
    IReadOnlyList<ForecastInflowSource> InflowSources,
    /// <summary>CSH-202: machine-readable reasons when this week is in shortfall.</summary>
    IReadOnlyList<string> DeficitReasons,
    /// <summary>G6: the unpaid payables that make up ExpectedOutflows for this week.</summary>
    IReadOnlyList<ForecastOutflowSource>? OutflowSources = null);

/// <summary>One unpaid payable outflow shown in a forecast week.</summary>
public sealed record ForecastOutflowSource(
    Guid PayableId,
    string SourceType,
    Guid SourceId,
    DateOnly DueDate,
    decimal Amount);

/// <summary>CSH-202: one receivable inflow source shown in a forecast week.</summary>
public sealed record ForecastInflowSource(
    Guid ReceivableId,
    string SourceType,
    Guid SourceId,
    string Confidence,
    int ProbabilityPct,
    decimal Amount,
    decimal ExpectedInflow);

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
    string Currency,
    DateOnly OpeningBalanceDate,
    bool Configured);

/// <summary>BR-CSH-06: set the opening balance used in week 1 of the project forecast.</summary>
public sealed record UpdateForecastSettingsRequest(
    decimal OpeningBalanceAmount,
    string? Currency = null,
    DateOnly? OpeningBalanceDate = null);
