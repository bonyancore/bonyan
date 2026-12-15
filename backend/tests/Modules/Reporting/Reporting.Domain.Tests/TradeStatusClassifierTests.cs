using Construction.Reporting.Core.Domain;
using Xunit;

namespace Construction.Reporting.Domain.Tests;

public sealed class TradeStatusClassifierTests
{
    [Fact]
    public void Golden_plumbing_is_late_and_lists_every_failed_indicator()
    {
        var (status, reasons) = TradeStatusClassifier.Classify(1_200_000m, 0.4m, 0.8889m, 0.80m);
        Assert.Equal("late", status);
        Assert.Equal(["spi_below_late", "cpi_below_risk"], reasons);
    }

    [Fact]
    public void No_budget_wins_over_everything() =>
        Assert.Equal("no_budget", TradeStatusClassifier.Classify(null, 1m, 0.1m, 0.1m).Status);

    [Fact]
    public void Full_progress_is_complete_and_none_is_not_started()
    {
        Assert.Equal("complete", TradeStatusClassifier.Classify(100m, 1m, 0.1m, 0.1m).Status);
        Assert.Equal("not_started", TradeStatusClassifier.Classify(100m, null, null, null).Status);
    }

    [Fact]
    public void A_missing_ratio_is_skipped_not_read_as_zero() =>
        Assert.Equal("on_track", TradeStatusClassifier.Classify(100m, 0.5m, null, null).Status);
}
