using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Ledger;

/// <summary>
/// Reads the ledger. Rows page by id (UUIDv7 is time ordered, so the cursor is both stable and
/// chronological) and totals always come back **per measure**: the summary has no property that adds
/// committed, accrued, invoiced and paid together (BR-X-02).
/// </summary>
internal sealed class LedgerReader(
    CostDbContext db,
    ITenantBaseCurrency baseCurrency) : ILedgerReader
{
    public const int MaxPageSize = 200;

    public async Task<LedgerEntryPage> ListAsync(
        LedgerQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.Limit is < 1 or > MaxPageSize)
        {
            throw new DomainRuleViolation(CostErrorCodes.LedgerPageLimit);
        }

        var rows = db.Entries.AsNoTracking();

        if (query.ProjectId is { } projectId)
        {
            rows = rows.Where(e => e.ProjectId == projectId);
        }
        else if (query.VisibleProjectIds is { } visibleProjectIds)
        {
            rows = rows.Where(e => visibleProjectIds.Contains(e.ProjectId));
        }

        if (query.WorkPackageId is { } workPackageId)
        {
            rows = rows.Where(e => e.WorkPackageId == workPackageId);
        }

        if (query.CostCodeId is { } costCodeId)
        {
            rows = rows.Where(e => e.CostCodeId == costCodeId);
        }

        if (query.Measure is { } measure)
        {
            rows = rows.Where(e => e.Measure == measure);
        }

        if (query.PeriodId is { } periodId)
        {
            rows = rows.Where(e => e.PeriodId == periodId);
        }

        if (query.From is { } from)
        {
            rows = rows.Where(e => e.PostingDate >= from);
        }

        if (query.To is { } to)
        {
            rows = rows.Where(e => e.PostingDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!Guid.TryParse(query.Cursor, out var cursor))
            {
                throw new DomainRuleViolation(CostErrorCodes.LedgerCursorInvalid);
            }

            rows = rows.Where(e => e.Id < cursor);
        }

        var page = await rows
            .OrderByDescending(e => e.Id)
            .Take(query.Limit + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var hasMore = page.Count > query.Limit;

        if (hasMore)
        {
            page.RemoveAt(page.Count - 1);
        }

        return new LedgerEntryPage(
            page.Select(ToDto).ToList(),
            hasMore ? page[^1].Id.ToString() : null);
    }

    public async Task<LedgerSummary> SummaryAsync(
        Guid projectId,
        Guid? periodId,
        CancellationToken cancellationToken = default)
    {
        var rows = db.Entries.AsNoTracking().Where(e => e.ProjectId == projectId);

        if (periodId is { } id)
        {
            rows = rows.Where(e => e.PeriodId == id);
        }

        var byMeasure = await rows
            .GroupBy(e => e.Measure)
            .Select(g => new
            {
                Measure = g.Key,
                AmountBase = g.Sum(e => e.AmountBase),
                Count = g.Count()
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byCategory = await rows
            .GroupBy(e => new { e.CostCategory, e.Measure })
            .Select(g => new
            {
                g.Key.CostCategory,
                g.Key.Measure,
                AmountBase = g.Sum(e => e.AmountBase),
                Count = g.Count()
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        decimal Sum(CostMeasure measure) => byMeasure
            .Where(row => row.Measure == measure)
            .Select(row => row.AmountBase)
            .FirstOrDefault();

        var committed = Sum(CostMeasure.Committed);
        var accrued = Sum(CostMeasure.Accrued);
        var paid = Sum(CostMeasure.Paid);

        return new LedgerSummary(
            projectId,
            periodId,
            await ResolveCurrencyAsync(rows, cancellationToken).ConfigureAwait(false),
            byMeasure
                .OrderBy(row => row.Measure)
                .Select(row => new LedgerMeasureRow(
                    row.Measure.ToWireName(), row.AmountBase, row.Count))
                .ToList(),
            byCategory
                .OrderBy(row => row.CostCategory)
                .ThenBy(row => row.Measure)
                .Select(row => new LedgerCategoryRow(
                    row.CostCategory, row.Measure.ToWireName(), row.AmountBase, row.Count))
                .ToList(),
            OpenCommitment: committed - accrued,
            AccruedNotPaid: accrued - paid);
    }

    public async Task<decimal> SumMeasureAsync(
        Guid projectId,
        Guid? periodId,
        CostMeasure measure,
        CancellationToken cancellationToken = default)
    {
        var rows = db.Entries.AsNoTracking()
            .Where(e => e.ProjectId == projectId && e.Measure == measure);

        if (periodId is { } id)
        {
            rows = rows.Where(e => e.PeriodId == id);
        }

        return await rows
            .Select(e => (decimal?)e.AmountBase)
            .SumAsync(cancellationToken)
            .ConfigureAwait(false) ?? 0m;
    }

    public async Task<LedgerUnallocated> UnallocatedAsync(
        Guid projectId,
        Guid? periodId,
        CancellationToken cancellationToken = default)
    {
        var rows = db.Entries.AsNoTracking()
            .Where(e => e.ProjectId == projectId
                && (e.WorkPackageId == null || e.CostCodeId == null));

        if (periodId is { } id)
        {
            rows = rows.Where(e => e.PeriodId == id);
        }

        var grouped = await rows
            .GroupBy(e => new { e.CostCategory, e.Measure })
            .Select(g => new LedgerUnallocatedRow(
                g.Key.CostCategory,
                g.Key.Measure.ToWireName(),
                g.Sum(e => e.AmountBase),
                g.Count()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new LedgerUnallocated(
            projectId,
            periodId,
            grouped
                .OrderBy(row => row.CostCategory)
                .ThenBy(row => row.Measure, StringComparer.Ordinal)
                .ToList());
    }

    private async Task<string> ResolveCurrencyAsync(
        IQueryable<Core.Domain.Ledger.CostEntry> rows, CancellationToken cancellationToken)
    {
        var fromLedger = await rows
            .Select(e => e.Currency)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(fromLedger))
        {
            return fromLedger;
        }

        return await baseCurrency.GetAsync(cancellationToken).ConfigureAwait(false) ?? "SAR";
    }

    private static LedgerEntryDto ToDto(Core.Domain.Ledger.CostEntry entry) => new(
        entry.Id,
        entry.ProjectId,
        entry.WorkPackageId,
        entry.CostCodeId,
        entry.CostCategory,
        entry.Measure.ToWireName(),
        entry.Kind.ToWireName(),
        entry.Amount,
        entry.Currency,
        entry.FxRate,
        entry.AmountBase,
        entry.VatAmountBase,
        entry.PostingDate,
        entry.OriginalPostingDate,
        entry.IsLatePosting,
        entry.PeriodId,
        entry.SourceType,
        entry.SourceId,
        entry.SourceLineId,
        entry.SourceVersion,
        entry.PostingKey,
        entry.ReversesEntryId,
        entry.GroupId,
        entry.Reason);
}
