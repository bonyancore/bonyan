using Construction.Kernel;

namespace Construction.Planning.Core.Domain.Progress;

public sealed record ProgressRollupActivity(Guid ActivityId, Guid WorkPackageId, string Method,
    string? UnitCode, decimal? PlannedQuantity, int DurationDays, decimal VerifiedPct);
public sealed record ProgressRollupResult(IReadOnlyDictionary<Guid, decimal> WorkPackagePercentages,
    decimal ProjectPercentage, string WeightBasis);

/// <summary>Calculates verified progress without exposing Cost amounts to Planning API callers.</summary>
public static class ProgressRollupCalculator
{
    public static ProgressRollupResult Calculate(IReadOnlyCollection<ProgressRollupActivity> activities,
        IReadOnlyDictionary<Guid, decimal>? approvedBudgetWeights)
    {
        ArgumentNullException.ThrowIfNull(activities);
        var wpProgress = new Dictionary<Guid, decimal>();
        foreach (var group in activities.GroupBy(x => x.WorkPackageId))
        {
            var rows = group.ToArray();
            if (rows.Any(x => x.VerifiedPct < 0 || x.VerifiedPct > 100) || rows.Select(x => x.Method).Distinct().Count() != 1)
                throw new DomainRuleViolation("planning.progress_rollup_invalid");
            var method = rows[0].Method;
            if (method == "quantity" && rows.Select(x => x.UnitCode).Distinct(StringComparer.Ordinal).Count() > 1)
                throw new DomainRuleViolation("planning.mixed_units_weight");
            decimal Weight(ProgressRollupActivity row) => method switch
            {
                "quantity" when row.PlannedQuantity is > 0 => row.PlannedQuantity.Value,
                "quantity" => throw new DomainRuleViolation("planning.progress_rollup_invalid"),
                "stage" or "milestone" => Math.Max(0, row.DurationDays),
                _ => throw new DomainRuleViolation("planning.progress_rollup_invalid")
            };
            var weights = rows.Select(Weight).ToArray();
            if (weights.Sum() == 0) Array.Fill(weights, 1m);
            wpProgress[group.Key] = Round(rows.Select((row, index) => row.VerifiedPct * weights[index]).Sum() / weights.Sum());
        }
        if (wpProgress.Count == 0) return new ProgressRollupResult(wpProgress, 0, "equal");
        var hasCompleteWeights = approvedBudgetWeights is not null && wpProgress.Keys.All(id =>
            approvedBudgetWeights.TryGetValue(id, out var weight) && weight > 0);
        var totalBudget = hasCompleteWeights ? wpProgress.Keys.Sum(id => approvedBudgetWeights!.GetValueOrDefault(id)) : 0;
        var basis = totalBudget > 0 ? "budget" : "equal";
        var numerator = wpProgress.Sum(pair => pair.Value *
            (basis == "budget" ? Math.Max(0, approvedBudgetWeights!.GetValueOrDefault(pair.Key)) : 1m));
        return new ProgressRollupResult(wpProgress, Round(numerator / (basis == "budget" ? totalBudget : wpProgress.Count)), basis);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
