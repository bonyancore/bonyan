namespace Construction.Reporting.Core.Domain;

public sealed record StatusThresholds(decimal LateSpi = 0.85m, decimal RiskSpi = 0.90m, decimal RiskCpi = 0.95m);

/// <summary>
/// BR-RPT-04: the first matching rule names the status; the reasons list every indicator that failed.
/// A ratio that does not exist is skipped, never treated as zero.
/// </summary>
public static class TradeStatusClassifier
{
    public static (string Status, IReadOnlyList<string> Reasons) Classify(
        decimal? budget, decimal? actualFraction, decimal? cpi, decimal? spi, StatusThresholds? thresholds = null)
    {
        var t = thresholds ?? new StatusThresholds();
        if (budget is null or 0m)
            return ("no_budget", ["no_budget"]);
        if (actualFraction >= 1m)
            return ("complete", ["complete"]);
        if (actualFraction is null or 0m)
            return ("not_started", ["not_started"]);

        var reasons = new List<string>();
        var late = spi < t.LateSpi;
        if (late)
            reasons.Add("spi_below_late");
        else if (spi < t.RiskSpi)
            reasons.Add("spi_below_risk");
        if (cpi < t.RiskCpi)
            reasons.Add("cpi_below_risk");

        return (late ? "late" : reasons.Count > 0 ? "at_risk" : "on_track", reasons);
    }
}
