using Construction.Cost.Core.Domain.EarnedValue;
using Xunit;

namespace Construction.Cost.Domain.Tests.EarnedValue;

public sealed class EarnedValueCalculatorTests
{
    [Fact]
    public void Golden_case_matches_cost_control_specification()
    {
        var result = EarnedValueCalculator.Calculate(
            bac: 1_200_000m,
            plannedPercent: 50m,
            actualPercent: 40m,
            accruedCost: 540_000m);

        Assert.Equal(600_000m, result.Pv);
        Assert.Equal(480_000m, result.Ev);
        Assert.Equal(-60_000m, result.Cv);
        Assert.Equal(-120_000m, result.Sv);
        Assert.Equal(0.88888889m, result.Cpi);
        Assert.Equal(0.80000000m, result.Spi);
        Assert.Equal("ev-1.0", result.FormulaVersion);
    }

    [Fact]
    public void Zero_ac_or_pv_produces_null_ratio()
    {
        var result = EarnedValueCalculator.Calculate(
            bac: 0m,
            plannedPercent: 0m,
            actualPercent: 40m,
            accruedCost: 0m);

        Assert.Null(result.Cpi);
        Assert.Null(result.Spi);
        Assert.Equal(0m, result.Pv);
        Assert.Equal(0m, result.Ev);
    }

    [Fact]
    public void Planned_percent_is_linearly_interpolated_between_baseline_points()
    {
        var curve = new[]
        {
            new PlannedCurvePoint(new DateOnly(2026, 1, 11), 75m),
            new PlannedCurvePoint(new DateOnly(2026, 1, 1), 25m)
        };

        Assert.Equal(50m, EarnedValueCalculator.PlannedPercentAt(curve, new DateOnly(2026, 1, 6)));
        Assert.Equal(75m, EarnedValueCalculator.PlannedPercentAt(curve, new DateOnly(2026, 1, 11)));
    }

    [Fact]
    public void Planned_percent_rejects_dates_outside_curve_instead_of_extrapolating()
    {
        var curve = new[]
        {
            new PlannedCurvePoint(new DateOnly(2026, 1, 1), 20m),
            new PlannedCurvePoint(new DateOnly(2026, 1, 11), 80m)
        };

        Assert.Throws<InvalidOperationException>(() =>
            EarnedValueCalculator.PlannedPercentAt(curve, new DateOnly(2025, 12, 31)));
    }

    [Fact]
    public void Aggregate_calculates_ratios_from_summed_values_not_average_child_ratios()
    {
        var leaves = new[]
        {
            EarnedValueCalculator.Calculate(100m, 50m, 100m, 200m),
            EarnedValueCalculator.Calculate(900m, 100m, 0m, 100m)
        };

        var result = EarnedValueCalculator.Aggregate(leaves);

        Assert.Equal(1_000m, result.Bac);
        Assert.Equal(950m, result.Pv);
        Assert.Equal(100m, result.Ev);
        Assert.Equal(300m, result.Ac);
        Assert.Equal(0.33333333m, result.Cpi);
        Assert.Equal(0.10526316m, result.Spi);
    }

    [Theory]
    [InlineData(-1, 10, 10)]
    [InlineData(10, -1, 10)]
    [InlineData(10, 10, 101)]
    public void Invalid_bac_or_percentage_is_rejected(
        decimal bac,
        decimal plannedPercent,
        decimal actualPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EarnedValueCalculator.Calculate(bac, plannedPercent, actualPercent, 0m));
    }

    [Fact]
    public void Money_results_round_away_from_zero_to_four_places()
    {
        var result = EarnedValueCalculator.Calculate(
            bac: 1.0001m,
            plannedPercent: 50m,
            actualPercent: 50m,
            accruedCost: 0m);

        Assert.Equal(0.5001m, result.Pv);
        Assert.Equal(0.5001m, result.Ev);
    }
}
