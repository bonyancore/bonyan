using Construction.Cash.Infrastructure.Persistence;
using Construction.Contracts.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Portfolio;

/// <summary>
/// Implements the Contracts read port so a retention release DTO can expose its receivable
/// and collection state without querying Cash tables directly (G15).
/// </summary>
internal sealed class RetentionReleaseReceivableQuery(CashDbContext db) : IRetentionReleaseReceivableQuery
{
    private const string RetentionReleaseSourceType = "retention_release";

    public async Task<IReadOnlyDictionary<Guid, RetentionReleaseReceivableInfo>> GetByReleaseIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> releaseIds,
        CancellationToken ct = default)
    {
        if (releaseIds.Count == 0)
            return new Dictionary<Guid, RetentionReleaseReceivableInfo>();

        var idSet = releaseIds.ToHashSet();
        var rows = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                && r.SourceType == RetentionReleaseSourceType
                && idSet.Contains(r.SourceId))
            .Select(r => new RetentionReleaseReceivableInfo(
                r.Id,
                r.SourceId,
                r.Received,
                r.ReceivedDate,
                r.ReceivedAmountBase))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows
            .GroupBy(r => r.ReleaseId)
            .ToDictionary(g => g.Key, g => g.First());
    }
}
