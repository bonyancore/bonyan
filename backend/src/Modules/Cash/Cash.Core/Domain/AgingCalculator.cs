using Construction.Cash.Contracts.Dtos;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Canonical aging bucket calculator for Cash receivables and payables (Phase 6.2).
/// Never sums incompatible currencies; groups totals per currency.
/// </summary>
public static class AgingCalculator
{
    public static readonly string[] BucketOrder = ["current", "1_30", "31_60", "61_90", "over_90"];

    public static string Classify(DateOnly dueDate, DateOnly asOfDate)
    {
        var daysPastDue = asOfDate.DayNumber - dueDate.DayNumber;
        return daysPastDue switch
        {
            <= 0 => "current",
            <= 30 => "1_30",
            <= 60 => "31_60",
            <= 90 => "61_90",
            _ => "over_90"
        };
    }

    public static AgingReportDto Build(
        string kind,
        DateOnly asOfDate,
        Guid? projectId,
        IEnumerable<(string Currency, DateOnly DueDate, decimal Amount)> items)
    {
        var byCurrency = items
            .GroupBy(i => i.Currency.ToUpperInvariant(), StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(group =>
            {
                var grouped = group
                    .GroupBy(i => Classify(i.DueDate, asOfDate), StringComparer.Ordinal)
                    .ToDictionary(b => b.Key, b => new AgingBucketDto(b.Key, b.Count(), decimal.Round(b.Sum(x => x.Amount), 4, MidpointRounding.AwayFromZero)), StringComparer.Ordinal);

                var buckets = BucketOrder
                    .Select(name => grouped.TryGetValue(name, out var b) ? b : new AgingBucketDto(name, 0, 0m))
                    .ToArray();

                return new CurrencyAgingDto(
                    group.Key,
                    decimal.Round(group.Sum(x => x.Amount), 4, MidpointRounding.AwayFromZero),
                    group.Count(),
                    buckets);
            })
            .ToArray();

        return new AgingReportDto(kind, asOfDate, projectId, byCurrency);
    }
}
