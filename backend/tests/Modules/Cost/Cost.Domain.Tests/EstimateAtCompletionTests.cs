using Construction.Cost.Core.Domain.EarnedValue;
using Xunit;

namespace Construction.Cost.Domain.Tests;

public sealed class EstimateAtCompletionTests
{
    [Fact]
    public void Golden_plumbing_forecasts_1350000() =>
        Assert.Equal(1_350_000m, EarnedValueProjection.EstimateAtCompletion(1_200_000m, 480_000m, 540_000m));

    [Theory]
    [InlineData(0, 540000)]
    [InlineData(480000, 0)]
    public void No_forecast_without_both_earned_and_spent(int ev, int ac) =>
        Assert.Null(EarnedValueProjection.EstimateAtCompletion(1_200_000m, ev, ac));
}
