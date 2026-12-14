namespace Construction.Cost.Core.Domain.EarnedValue;

/// <summary>Identifiers of the inputs a calculation could not read, reported to the caller as-is.</summary>
public static class EarnedValueInputs
{
    /// <summary>The approved Planning schedule baseline curve (BR-CST-31). Not published on main yet.</summary>
    public const string ScheduleBaseline = "schedule_baseline";
}

/// <summary>
/// The outcome of one earned-value calculation. PV, SV and SPI are nullable because they need the
/// schedule baseline; they are null, never zero, when the baseline is missing, so a caller cannot
/// mistake "no baseline" for "zero plan".
/// </summary>
public sealed record ProjectedEarnedValue(
    decimal Bac,
    decimal? PlannedPercent,
    decimal ActualPercent,
    decimal AccruedCost,
    decimal? Pv,
    decimal Ev,
    decimal Cv,
    decimal? Sv,
    decimal? Cpi,
    decimal? Spi,
    string FormulaVersion,
    IReadOnlyList<string> MissingInputs);

/// <summary>
/// CST-204 formulas (spec 08 BR-CST-31…35) without the schedule-baseline curve, plus the full form
/// for when a real baseline arrives. Ratios are derived from the money values, never averaged.
/// </summary>
public static class EarnedValueProjection
{
    public const string FormulaVersion = "ev-1.0";

    private const int MoneyScale = 4;
    private const int RatioScale = 8;

    public static ProjectedEarnedValue Calculate(
        decimal bac,
        decimal? plannedPercent,
        decimal actualPercent,
        decimal accruedCost)
    {
        if (bac < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(bac), "BAC cannot be negative.");
        }

        ValidatePercent(actualPercent, nameof(actualPercent));

        if (plannedPercent is { } planned)
        {
            ValidatePercent(planned, nameof(plannedPercent));
        }

        var ev = RoundMoney(bac * actualPercent / 100m);
        var pv = plannedPercent is { } value ? RoundMoney(bac * value / 100m) : (decimal?)null;
        var cv = ev - accruedCost;
        var sv = pv is { } plannedValue ? ev - plannedValue : (decimal?)null;

        decimal? cpi = accruedCost == 0m
            ? null
            : decimal.Round(ev / accruedCost, RatioScale, MidpointRounding.AwayFromZero);

        decimal? spi = pv is null or 0m
            ? null
            : decimal.Round(ev / pv.Value, RatioScale, MidpointRounding.AwayFromZero);

        var missing = pv is null
            ? new[] { EarnedValueInputs.ScheduleBaseline }
            : Array.Empty<string>();

        return new ProjectedEarnedValue(
            bac,
            plannedPercent,
            actualPercent,
            accruedCost,
            pv,
            ev,
            cv,
            sv,
            cpi,
            spi,
            FormulaVersion,
            missing);
    }

    /// <summary>Cost performance: EV not yet spent against the accrued cost. Null when AC is zero.</summary>
    public static decimal? CostPerformanceIndex(decimal ev, decimal accruedCost) =>
        accruedCost == 0m
            ? null
            : decimal.Round(ev / accruedCost, RatioScale, MidpointRounding.AwayFromZero);

    /// <summary>
    /// EAC = BAC / CPI: the rest of the work is assumed to cost what the work so far cost.
    /// Computed from EV and AC directly so the rounded ratio adds no error. Null until both exist.
    /// </summary>
    public static decimal? EstimateAtCompletion(decimal budget, decimal ev, decimal accruedCost) =>
        ev <= 0m || accruedCost <= 0m ? null : RoundMoney(budget * accruedCost / ev);

    private static decimal RoundMoney(decimal amount) =>
        decimal.Round(amount, MoneyScale, MidpointRounding.AwayFromZero);

    private static void ValidatePercent(decimal percentage, string parameterName)
    {
        if (percentage is < 0m or > 100m)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Percentage must be between 0 and 100.");
        }
    }
}
