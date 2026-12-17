using Construction.Cash.Core.Application.Ports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence;

internal sealed class CashForecastProjectDirectory(CashDbContext db) : ICashForecastProjectDirectory
{
    public async Task<IReadOnlyList<Guid>> GetOpenProjectIdsAsync(
        Guid tenantId, int skip, int take, CancellationToken ct = default)
    {
        var query = db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && !r.Received)
            .Select(r => r.ProjectId)
            .Union(db.Payables
                .AsNoTracking()
                .Where(p => p.TenantId == tenantId && !p.Paid)
                .Select(p => p.ProjectId))
            .OrderBy(id => id);

        return await query.Skip(skip).Take(take).ToListAsync(ct).ConfigureAwait(false);
    }
}
