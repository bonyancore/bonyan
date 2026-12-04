using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class PartyDirectoryAdapter(CoreDbContext db) : IPartyDirectory
{
    public async Task<PartyDirectoryItem?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Parties.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.PartyNo, x.NameAr, x.NameEn, x.Status })
            .SingleOrDefaultAsync(ct);
        return p is null ? null : new PartyDirectoryItem(p.Id, p.PartyNo, p.NameAr, p.NameEn, p.Status.ToDbValue());
    }
}
