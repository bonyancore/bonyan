using Construction.Core.Infrastructure.Persistence;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

/// <summary>Read-only project labels for Platform task cards. Core owns the project table.</summary>
internal sealed class CoreTaskProjectLookup(CoreDbContext db) : ITaskProjectLookup
{
    public async Task<IReadOnlyDictionary<Guid, TaskProjectDto>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> projectIds,
        CancellationToken cancellationToken = default)
    {
        if (projectIds.Count == 0)
        {
            return new Dictionary<Guid, TaskProjectDto>();
        }

        var ids = projectIds.Distinct().ToArray();
        var rows = await db.Projects
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new TaskProjectDto(p.Id, p.Code, p.NameEn, p.NameAr))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.ToDictionary(x => x.Id);
    }
}
