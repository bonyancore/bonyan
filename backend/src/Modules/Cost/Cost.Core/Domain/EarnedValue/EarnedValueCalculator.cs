namespace Construction.Cost.Core.Domain.EarnedValue;

public sealed record PlannedCurvePoint(DateOnly AsOfDate, decimal PlannedPercent);

public sealed record EarnedValueResult(
    decimal Bac,
    decimal PlannedPercent,
    decimal ActualPercent,
    decimal Ac,
    decimal Pv,
    decimal Ev,
    decimal Cv,
    decimal Sv,
    decimal? Cpi,
    decimal? Spi,
    string FormulaVersion);

/// <summary>
/// Pure CST-204 earned-value formulas from Notion 08 Cost Control, BR-CST-31…36.
/// Percent inputs and outputs use the Planning contract's 0–100 percentage scale.
/// </summary>
public static class EarnedValueCalculator
{
    public const string CurrentFormulaVersion = "ev-1.0";
    private const int MoneyScale = 4;
    private const int StoredRatioScale = 8;

    public static EarnedValueResult Calculate(
        decimal bac,
        decimal plannedPercent,
        decimal actualPercent,
        decimal accruedCost)
    {
        ValidateBac(bac);
        ValidatePercent(plannedPercent, nameof(plannedPercent));
        ValidatePercent(actualPercent, nameof(actualPercent));

        var pv = RoundMoney(bac * plannedPercent / 100m);
        var ev = RoundMoney(bac * actualPercent / 100m);

        return CreateResult(
            bac,
            plannedPercent,
            actualPercent,
            accruedCost,
            pv,
            ev);
    }

    /// <summary>
    /// Interpolates only when the requested date is covered by the supplied curve. Extrapolation is
    /// intentionally rejected because the specification defines interpolation between points only.
    /// </summary>
    public static decimal PlannedPercentAt(
        IEnumerable<PlannedCurvePoint> curve,
        DateOnly statusDate)
    {
        ArgumentNullException.ThrowIfNull(curve);

        var points = curve.OrderBy(point => point.AsOfDate).ToArray();
        if (points.Length == 0)
        {
            throw new ArgumentException("A baseline curve must contain at least one point.", nameof(curve));
        }

        for (var index = 0; index < points.Length; index++)
        {
            ValidatePercent(points[index].PlannedPercent, nameof(curve));
            if (index > 0 && points[index - 1].AsOfDate == points[index].AsOfDate)
            {
                throw new ArgumentException("A baseline curve cannot contain duplicate dates.", nameof(curve));
            }

            if (points[index].AsOfDate == statusDate)
            {
                return points[index].PlannedPercent;
            }
        }

        for (var index = 1; index < points.Length; index++)
        {
            var left = points[index - 1];
            var right = points[index];
            if (left.AsOfDate < statusDate && statusDate < right.AsOfDate)
            {
                var elapsed = statusDate.DayNumber - left.AsOfDate.DayNumber;
                var span = right.AsOfDate.DayNumber - left.AsOfDate.DayNumber;
                return left.PlannedPercent
                    + (right.PlannedPercent - left.PlannedPercent) * elapsed / span;
            }
        }

        throw new InvalidOperationException(
            "The baseline curve does not bracket the requested status date.");
    }

    /// <summary>
    /// Rolls up leaf values by summing money values first, then derives the parent ratios from those
    /// sums. Child ratios are never averaged.
    /// </summary>
    public static EarnedValueResult Aggregate(IEnumerable<EarnedValueResult> leafValues)
    {
        ArgumentNullException.ThrowIfNull(leafValues);
        var values = leafValues.ToArray();
        if (values.Length == 0)
        {
            throw new ArgumentException("At least one leaf value is required.", nameof(leafValues));
        }

        if (values.Any(value => value.FormulaVersion != CurrentFormulaVersion))
        {
            throw new ArgumentException("All values must use the current formula version.", nameof(leafValues));
        }

        var bac = values.Sum(value => value.Bac);
        var pv = values.Sum(value => value.Pv);
        var ev = values.Sum(value => value.Ev);
        var ac = values.Sum(value => value.Ac);
        var plannedPercent = bac == 0m ? 0m : decimal.Round(pv / bac * 100m, StoredRatioScale, MidpointRounding.AwayFromZero);
        var actualPercent = bac == 0m ? 0m : decimal.Round(ev / bac * 100m, StoredRatioScale, MidpointRounding.AwayFromZero);

        return CreateResult(bac, plannedPercent, actualPercent, ac, pv, ev);
    }

    private static EarnedValueResult CreateResult(
        decimal bac,
        decimal plannedPercent,
        decimal actualPercent,
        decimal ac,
        decimal pv,
        decimal ev)
    {
        var cv = ev - ac;
        var sv = ev - pv;
        decimal? cpi = ac == 0m
            ? null
            : decimal.Round(ev / ac, StoredRatioScale, MidpointRounding.AwayFromZero);
        decimal? spi = pv == 0m
            ? null
            : decimal.Round(ev / pv, StoredRatioScale, MidpointRounding.AwayFromZero);

        return new EarnedValueResult(
            bac, plannedPercent, actualPercent, ac, pv, ev, cv, sv, cpi, spi,
            CurrentFormulaVersion);
    }

    private static decimal RoundMoney(decimal amount) =>
        decimal.Round(amount, MoneyScale, MidpointRounding.AwayFromZero);

    private static void ValidateBac(decimal bac)
    {
        if (bac < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(bac), "BAC cannot be negative.");
        }
    }

    private static void ValidatePercent(decimal percentage, string parameterName)
    {
        if (percentage is < 0m or > 100m)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Percentage must be between 0 and 100.");
        }
    }
}

