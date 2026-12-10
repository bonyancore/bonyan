using Construction.Cost.Core.Domain.EarnedValue;
using Xunit;

namespace Construction.Cost.Domain.Tests.EarnedValue;

/// <summary>
/// BR-CST-31…35 for the projection: the golden case, the missing-baseline case, the null-ratio
/// rules and the frozen formula version. PV is null, never zero, when no baseline exists.
/// </summary>
public sealed class EarnedValueProjectionTests
{
    private const decimal Bac = 1_200_000m;

    [Fact]
    public void Golden_case_with_a_baseline_matches_the_specification_numbers()
    {
        var value = EarnedValueProjection.Calculate(Bac, plannedPercent: 50m, actualPercent: 40m, accruedCost: 540_000m);

        Assert.Equal(600_000m, value.Pv);
        Assert.Equal(480_000m, value.Ev);
        Assert.Equal(-60_000m, value.Cv);
        Assert.Equal(-120_000m, value.Sv);
        Assert.Equal(0.88888889m, value.Cpi);
        Assert.Equal(0.8m, value.Spi);
        Assert.Empty(value.MissingInputs);
        Assert.Equal("ev-1.0", value.FormulaVersion);
    }

    [Fact]
    public void Without_a_baseline_PV_SV_and_SPI_are_null_and_the_missing_input_is_named()
    {
        var value = EarnedValueProjection.Calculate(Bac, plannedPercent: null, actualPercent: 40m, accruedCost: 540_000m);

        Assert.Null(value.Pv);
        Assert.Null(value.Sv);
        Assert.Null(value.Spi);
        Assert.Equal(480_000m, value.Ev);
        Assert.Equal(-60_000m, value.Cv);
        Assert.Equal(0.88888889m, value.Cpi);
        Assert.Equal([EarnedValueInputs.ScheduleBaseline], value.MissingInputs);
    }

    [Fact]
    public void Zero_accrued_cost_makes_CPI_null_rather_than_infinite()
    {
        var value = EarnedValueProjection.Calculate(Bac, 50m, 40m, accruedCost: 0m);

        Assert.Null(value.Cpi);
        Assert.Equal(480_000m, value.Ev);
    }

    [Fact]
    public void Zero_planned_value_makes_SPI_null()
    {
        var value = EarnedValueProjection.Calculate(Bac, plannedPercent: 0m, actualPercent: 40m, accruedCost: 10m);

        Assert.Equal(0m, value.Pv);
        Assert.Null(value.Spi);
        Assert.Empty(value.MissingInputs);
    }

    [Fact]
    public void Zero_BAC_gives_zero_money_and_no_ratio()
    {
        var value = EarnedValueProjection.Calculate(0m, 50m, 40m, accruedCost: 0m);

        Assert.Equal(0m, value.Pv);
        Assert.Equal(0m, value.Ev);
        Assert.Equal(0m, value.Cv);
        Assert.Null(value.Cpi);
        Assert.Null(value.Spi);
    }

    [Fact]
    public void Full_and_zero_progress_are_both_allowed()
    {
        Assert.Equal(0m, EarnedValueProjection.Calculate(Bac, 0m, 0m, 0m).Ev);
        Assert.Equal(Bac, EarnedValueProjection.Calculate(Bac, 100m, 100m, 0m).Ev);
    }

    [Fact]
    public void Money_is_rounded_to_four_decimals_once()
    {
        var value = EarnedValueProjection.Calculate(1_000_000m, 33.3333m, 33.3333m, 0m);

        Assert.Equal(333_333.0000m, value.Ev);
    }

    [Theory]
    [InlineData(-0.0001)]
    [InlineData(100.0001)]
    public void A_percentage_outside_zero_to_hundred_is_rejected(decimal actualPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EarnedValueProjection.Calculate(Bac, 50m, actualPercent, 0m));
    }

    [Fact]
    public void A_negative_BAC_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EarnedValueProjection.Calculate(-1m, 50m, 40m, 0m));
    }
}
