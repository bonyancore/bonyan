using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Queries;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.EarnedValue;

internal sealed class CostTrendQuery(CostDbContext db) : ICostTrendQuery
{
    public async Task<CostTrendSeries> GetAsync(
        Guid projectId, IReadOnlyList<DateOnly> asOfDates, CancellationToken cancellationToken = default)
    {
        if (asOfDates.Count == 0)
            return new CostTrendSeries([], []);

        var last = asOfDates[^1];
        var entries = await db.Entries.AsNoTracking()
            .Where(x => x.ProjectId == projectId
                        && x.PostingDate <= last
                        && (x.Measure == CostMeasure.Committed || x.Measure == CostMeasure.Paid))
            .Select(x => new { x.Measure, x.PostingDate, x.AmountBase })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var committed = entries.Where(x => x.Measure == CostMeasure.Committed)
            .Select(x => (x.PostingDate, x.AmountBase)).ToList();
        var paid = entries.Where(x => x.Measure == CostMeasure.Paid)
            .Select(x => (x.PostingDate, x.AmountBase)).ToList();

        return new CostTrendSeries(
            Cumulative(committed, asOfDates),
            Cumulative(paid, asOfDates));
    }

    private static decimal[] Cumulative(
        List<(DateOnly PostingDate, decimal AmountBase)> entries, IReadOnlyList<DateOnly> asOfDates) =>
        entries.Count == 0
            ? []
            : asOfDates.Select(date => entries.Where(x => x.PostingDate <= date).Sum(x => x.AmountBase)).ToArray();
}
