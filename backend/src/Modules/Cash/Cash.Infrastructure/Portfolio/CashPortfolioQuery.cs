using Construction.Cash.Contracts;
using Construction.Cash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Portfolio;

internal sealed class CashPortfolioQuery(CashDbContext db) : ICashPortfolioQuery
{
    public async Task<IReadOnlyList<ProjectCashSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        if (projectIds.Count == 0)
            return [];

        var idSet = projectIds.ToHashSet();

        var receivedGroups = await db.Receivables.AsNoTracking()
            .Where(r => idSet.Contains(r.ProjectId) && r.Received
                && (r.ReceivedDate == null || r.ReceivedDate <= asOf))
            .GroupBy(r => r.ProjectId)
            .Select(g => new
            {
                ProjectId = g.Key,
                Count = g.Count(),
                ReceivedAmount = g.Sum(r => r.ReceivedAmountBase ?? r.AmountBase),
                OriginalAmount = g.Sum(r => r.AmountBase)
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var unreceivedGroups = await db.Receivables.AsNoTracking()
            .Where(r => idSet.Contains(r.ProjectId) && (!r.Received
                || (r.ReceivedDate != null && r.ReceivedDate > asOf)))
            .GroupBy(r => r.ProjectId)
            .Select(g => new
            {
                ProjectId = g.Key,
                Count = g.Count(),
                Amount = g.Sum(r => r.AmountBase)
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var received = receivedGroups.ToDictionary(x => x.ProjectId);
        var unreceived = unreceivedGroups.ToDictionary(x => x.ProjectId);

        var result = new List<ProjectCashSummary>();
        foreach (var projectId in idSet)
        {
            var hasReceived = received.TryGetValue(projectId, out var r);
            var hasUnreceived = unreceived.TryGetValue(projectId, out var u);
            if (!hasReceived && !hasUnreceived)
                continue;

            var collected = hasReceived ? r!.ReceivedAmount : 0m;
            var residual = hasReceived ? Math.Max(0m, r!.OriginalAmount - r.ReceivedAmount) : 0m;
            var outstanding = (hasUnreceived ? u!.Amount : 0m) + residual;
            result.Add(new ProjectCashSummary(projectId, collected, outstanding));
        }

        return result;
    }
}