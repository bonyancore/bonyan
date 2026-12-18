using Construction.Contracts.Contracts;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Portfolio;

internal sealed class ContractsPortfolioQuery(ContractsDbContext db) : IContractsPortfolioQuery
{
    public async Task<IReadOnlyList<ProjectContractsSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        if (projectIds.Count == 0)
            return [];

        var idSet = projectIds.ToHashSet();

        var contractRows = await db.Contracts.AsNoTracking()
            .Where(c => idSet.Contains(c.ProjectId)
                && (c.Status == ContractStatus.Signed
                    || c.Status == ContractStatus.Active
                    || c.Status == ContractStatus.Suspended
                    || c.Status == ContractStatus.Completed))
            .Select(c => new { c.ProjectId, c.Currency, c.CurrentContractValue })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var applicationRows = await db.PaymentApplications.AsNoTracking()
            .Where(a => idSet.Contains(a.ProjectId))
            .Select(a => new { a.ProjectId, a.Status })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var retentionContracts = await db.Contracts.AsNoTracking()
            .Where(c => idSet.Contains(c.ProjectId))
            .Select(c => new { c.Id, c.ProjectId, c.Currency })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var contractById = retentionContracts.ToDictionary(c => c.Id);

        var retentionEntries = await db.RetentionLedgerEntries.AsNoTracking()
            .Where(e => contractById.Keys.Contains(e.ContractId))
            .Select(e => new
            {
                e.ContractId,
                e.EntryType,
                e.Amount,
                e.BalanceAfter,
                e.EntryDate,
                e.CreatedAt
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var contractValueByProject = contractRows
            .GroupBy(x => x.ProjectId)
            .ToDictionary(
                g => g.Key,
                g => g.GroupBy(x => x.Currency)
                    .ToDictionary(cg => cg.Key, cg => cg.Sum(x => x.CurrentContractValue)));

        var applicationsByProject = applicationRows
            .GroupBy(x => x.ProjectId)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Pending = g.Count(x => x.Status == ApplicationStatus.PendingReview || x.Status == ApplicationStatus.Reviewed),
                    Submitted = g.Count(x => x.Status == ApplicationStatus.Submitted)
                });

        var latestBalanceByContract = retentionEntries
            .GroupBy(e => e.ContractId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(e => e.EntryDate)
                    .ThenByDescending(e => e.CreatedAt)
                    .First().BalanceAfter);

        var retentionByProject = latestBalanceByContract
            .Where(kv => contractById.ContainsKey(kv.Key))
            .GroupBy(kv => contractById[kv.Key].ProjectId)
            .ToDictionary(
                g => g.Key,
                g => g.GroupBy(x => contractById[x.Key].Currency)
                    .ToDictionary(cg => cg.Key, cg => cg.Sum(x => x.Value)));

        var result = new List<ProjectContractsSummary>();
        foreach (var projectId in idSet)
        {
            var hasContract = contractValueByProject.TryGetValue(projectId, out var contractValues);
            var hasApplication = applicationsByProject.TryGetValue(projectId, out var applicationCounts);
            var hasRetention = retentionByProject.TryGetValue(projectId, out var retentionValues);
            if (!hasContract && !hasApplication && !hasRetention)
                continue;

            result.Add(new ProjectContractsSummary(
                projectId,
                hasContract ? contractValues! : new Dictionary<string, decimal>(),
                hasApplication ? applicationCounts!.Pending : 0,
                hasApplication ? applicationCounts!.Submitted : 0,
                hasRetention ? retentionValues! : new Dictionary<string, decimal>()));
        }

        return result;
    }
}