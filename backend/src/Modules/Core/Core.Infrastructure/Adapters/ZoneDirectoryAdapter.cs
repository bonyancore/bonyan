using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class ZoneDirectoryAdapter(CoreDbContext db) : IZoneDirectory
{
    public async Task<bool> IsActiveAsync(
        Guid projectId,
        Guid zoneId,
        CancellationToken ct = default)
        => await db.Zones.AnyAsync(
            z => z.ProjectId == projectId && z.Id == zoneId && z.Status == ZoneStatus.Active,
            ct)
            .ConfigureAwait(false);
}
