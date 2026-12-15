using Construction.Cash.Contracts.Queries;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Application;

internal sealed class CashTrendQuery(CashDbContext db, ITenantContext tenantContext) : ICashTrendQuery
{
    public async Task<IReadOnlyList<decimal>> GetBalanceAsync(
        Guid projectId, IReadOnlyList<DateOnly> asOfDates, CancellationToken cancellationToken = default)
    {
        if (asOfDates.Count == 0 || !tenantContext.HasTenant)
            return [];

        var tenantId = tenantContext.Current.Value;
        var last = asOfDates[^1];

        var received = await db.Receivables.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ProjectId == projectId
                        && r.Received && r.ReceivedDate != null && r.ReceivedDate <= last)
            .Select(r => new { Date = r.ReceivedDate!.Value, Amount = r.ReceivedAmountBase ?? r.AmountBase })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var paid = await db.Payables.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.ProjectId == projectId
                        && p.Paid && p.PaidDate != null && p.PaidDate <= last)
            .Select(p => new { Date = p.PaidDate!.Value, Amount = p.PaidAmountBase ?? p.AmountBase })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (received.Count == 0 && paid.Count == 0)
            return [];

        return asOfDates
            .Select(date => received.Where(x => x.Date <= date).Sum(x => x.Amount)
                          - paid.Where(x => x.Date <= date).Sum(x => x.Amount))
            .ToArray();
    }
}
