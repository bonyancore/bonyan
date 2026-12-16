using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class ForecastDirtyRepository(CashDbContext db) : IForecastDirtyRepository
{
    public async Task<IReadOnlyList<ForecastDirtyItem>> GetDueAsync(
        Guid tenantId,
        DateTimeOffset dueBefore,
        DateTimeOffset? afterDirtySince,
        Guid? afterProjectId,
        int take,
        CancellationToken ct = default)
    {
        var query = db.ForecastDirtyStates
            .AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.DirtySince <= dueBefore);

        if (afterDirtySince.HasValue && afterProjectId.HasValue)
        {
            var since = afterDirtySince.Value;
            var afterProject = afterProjectId.Value;
            query = query.Where(d => d.DirtySince > since
                || (d.DirtySince == since && d.ProjectId.CompareTo(afterProject) > 0));
        }

        var rows = await query
            .OrderBy(d => d.DirtySince)
            .ThenBy(d => d.ProjectId)
            .Take(take)
            .Select(d => new ForecastDirtyItem(d.ProjectId, d.DirtySince, d.Reason, d.Version))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows;
    }
}
