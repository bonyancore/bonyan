using Construction.Cost.Contracts.Dtos;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Queries;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Financials;

internal sealed class CostFinancialsQuery(
    CostDbContext db,
    ITenantBaseCurrency baseCurrency,
    IClock clock,
    ICostPositionQuery? positionQuery = null) : ICostFinancialsQuery
{
    private sealed class GroupRow
    {
        public required Guid Id { get; init; }
        public decimal? Budget { get; init; }
        public Dictionary<CostMeasure, decimal> Measures { get; } = [];
        public List<SourceAggregate> Sources { get; } = [];
    }

    private sealed class SourceAggregate
    {
        public required string SourceType { get; init; }
        public required Guid SourceId { get; init; }
        public required CostMeasure Measure { get; init; }
        public decimal AmountBase { get; set; }
        public int EntryCount { get; set; }
        public DateOnly LatestPostingDate { get; set; }
    }

    public async Task<CostFinancialsView> GetAsync(
        Guid projectId,
        DateOnly? statusDate,
        bool byCostCode,
        CancellationToken cancellationToken = default)
    {
        var asOf = statusDate ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        var budget = await db.Budgets.AsNoTracking().Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.ProjectId == projectId && x.IsCurrent && x.Status == BudgetStatus.Approved,
                cancellationToken)
            .ConfigureAwait(false);

        var budgetRows = budget is null
            ? new Dictionary<Guid, decimal>()
            : byCostCode
                ? budget.Lines.GroupBy(x => x.CostCodeId).ToDictionary(g => g.Key, g => g.Sum(x => x.TotalAmount))
                : budget.Lines.GroupBy(x => x.WorkPackageId).ToDictionary(g => g.Key, g => g.Sum(x => x.TotalAmount));

        var entries = await db.Entries.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.PostingDate <= asOf)
            .Select(x => new
            {
                x.WorkPackageId,
                x.CostCodeId,
                x.Measure,
                x.AmountBase,
                x.SourceType,
                x.SourceId,
                x.PostingDate
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var groups = new Dictionary<Guid, GroupRow>();
        var orderedIds = new List<Guid>();
        GroupRow GetOrCreate(Guid id)
        {
            if (groups.TryGetValue(id, out var existing)) return existing;
            var row = new GroupRow
            {
                Id = id,
                Budget = budgetRows.TryGetValue(id, out var amount) ? amount : null
            };
            groups[id] = row;
            orderedIds.Add(id);
            return row;
        }

        foreach (var id in budgetRows.Keys) GetOrCreate(id);

        foreach (var entry in entries)
        {
            var id = byCostCode ? entry.CostCodeId : entry.WorkPackageId;
            if (id is null) continue;
            var row = GetOrCreate(id.Value);
            row.Measures[entry.Measure] = row.Measures.GetValueOrDefault(entry.Measure) + entry.AmountBase;

            var source = row.Sources.FirstOrDefault(s =>
                s.SourceType == entry.SourceType && s.SourceId == entry.SourceId && s.Measure == entry.Measure);
            if (source is null)
            {
                source = new SourceAggregate
                {
                    SourceType = entry.SourceType,
                    SourceId = entry.SourceId,
                    Measure = entry.Measure,
                    LatestPostingDate = entry.PostingDate
                };
                row.Sources.Add(source);
            }
            source.AmountBase += entry.AmountBase;
            source.EntryCount += 1;
            if (entry.PostingDate > source.LatestPostingDate) source.LatestPostingDate = entry.PostingDate;
        }

        var positions = new Dictionary<Guid, WorkPackageCostPosition>();
        if (!byCostCode && positionQuery is not null)
        {
            var position = await positionQuery.GetAsync(projectId, asOf, cancellationToken).ConfigureAwait(false);
            foreach (var wp in position.WorkPackages)
            {
                positions[wp.WorkPackageId] = wp;
                GetOrCreate(wp.WorkPackageId);
            }
        }

        var rows = orderedIds
            .Select(id => groups[id])
            .Select(row =>
            {
                decimal? Measure(CostMeasure measure) =>
                    row.Measures.TryGetValue(measure, out var amount) ? amount : null;

                var committed = Measure(CostMeasure.Committed);
                var accrued = Measure(CostMeasure.Accrued);
                var invoiced = Measure(CostMeasure.Invoiced);
                var paid = Measure(CostMeasure.Paid);
                var hasLedger = row.Measures.Count > 0;
                positions.TryGetValue(row.Id, out var wp);
                var ev = wp?.Ev;
                var eac = wp?.Eac;
                var costVariance = ev is { } evValue && accrued is { } accruedValue
                    ? evValue - accruedValue
                    : (decimal?)null;
                var forecastVariance = row.Budget is { } budgetValue && eac is { } eacValue
                    ? budgetValue - eacValue
                    : (decimal?)null;

                return new CostFinancialRowDto(
                    row.Id,
                    row.Budget,
                    committed,
                    accrued,
                    invoiced,
                    paid,
                    hasLedger ? (committed ?? 0m) - (accrued ?? 0m) : null,
                    hasLedger ? (accrued ?? 0m) - (paid ?? 0m) : null,
                    wp?.PlannedPercent,
                    wp?.Pv,
                    ev,
                    eac,
                    costVariance,
                    forecastVariance,
                    wp?.Cpi,
                    wp?.Spi,
                    row.Sources
                        .OrderBy(s => s.SourceType, StringComparer.Ordinal)
                        .ThenBy(s => s.SourceId)
                        .ThenBy(s => s.Measure)
                        .Select(s => new CostFinancialSourceDto(
                            s.SourceType,
                            s.SourceId,
                            s.Measure.ToWireName(),
                            s.AmountBase,
                            s.EntryCount,
                            s.LatestPostingDate))
                        .ToList());
            })
            .ToList();

        var currency = budget?.Currency;
        if (string.IsNullOrWhiteSpace(currency))
        {
            currency = await db.Entries.AsNoTracking()
                .Where(x => x.ProjectId == projectId && x.PostingDate <= asOf)
                .Select(x => x.Currency)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        if (string.IsNullOrWhiteSpace(currency))
        {
            currency = await baseCurrency.GetAsync(cancellationToken).ConfigureAwait(false);
        }

        return new CostFinancialsView(
            projectId,
            asOf,
            string.IsNullOrWhiteSpace(currency) ? "SAR" : currency,
            byCostCode ? "cost_code" : "work_package",
            rows);
    }
}
