using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence.Repositories;

internal sealed class ForecastDirtyTracker(CashDbContext db) : IForecastDirtyTracker
{
    public async Task MarkDirtyAsync(
        Guid tenantId,
        Guid projectId,
        string reason,
        DateTimeOffset now,
        CancellationToken ct = default)
    {
        var state = await db.ForecastDirtyStates
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.ProjectId == projectId, ct)
            .ConfigureAwait(false);

        if (state is null)
        {
            db.ForecastDirtyStates.Add(ForecastDirtyState.Create(tenantId, projectId, reason, now));
        }
        else
        {
            state.Mark(reason, now);
        }
    }
}
