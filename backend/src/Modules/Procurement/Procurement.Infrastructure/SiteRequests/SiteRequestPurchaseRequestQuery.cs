using Construction.Planning.Contracts;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.SiteRequests;

internal sealed class SiteRequestPurchaseRequestQuery(ProcurementDbContext db) : ISiteRequestPurchaseRequestQuery
{
    public async Task<Guid?> GetPurchaseRequestIdAsync(Guid siteRequestId, CancellationToken ct = default)
    {
        if (siteRequestId == Guid.Empty) return null;
        return await db.PurchaseRequests
            .AsNoTracking()
            .Where(request => request.SiteRequestId == siteRequestId)
            .Select(request => (Guid?)request.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> GetPurchaseRequestIdsAsync(
        IReadOnlyCollection<Guid> siteRequestIds, CancellationToken ct = default)
    {
        if (siteRequestIds is null || siteRequestIds.Count == 0)
        {
            return new Dictionary<Guid, Guid>();
        }

        var ids = siteRequestIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, Guid>();

        var rows = await db.PurchaseRequests
            .AsNoTracking()
            .Where(request => request.SiteRequestId != null && ids.Contains(request.SiteRequestId.Value))
            .Select(request => new { request.SiteRequestId, request.Id })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var result = new Dictionary<Guid, Guid>();
        foreach (var row in rows)
        {
            if (row.SiteRequestId is Guid siteId && !result.ContainsKey(siteId))
            {
                result[siteId] = row.Id;
            }
        }
        return result;
    }
}