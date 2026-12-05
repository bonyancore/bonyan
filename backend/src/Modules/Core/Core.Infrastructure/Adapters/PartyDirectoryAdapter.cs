using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class PartyDirectoryAdapter(CoreDbContext db) : IPartyDirectory
{
    public async Task<Result<PartyInfo>> ValidateActiveAsync(
        Guid partyId, string? requiredRole = null, CancellationToken ct = default)
    {
        if (partyId == Guid.Empty)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_not_found", "A party id is required."));

        var party = await db.Parties.AsNoTracking()
            .Where(x => x.Id == partyId)
            .Select(x => new
            {
                x.Id, x.PartyNo, x.NameAr, x.NameEn, x.Status,
                Roles = x.Roles.Select(r => r.Role).ToList()
            })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);

        if (party is null)
            return Result.Failure<PartyInfo>(Error.NotFound(
                "core.party_not_found", "Party not found."));

        // A blocked party is the case that matters most: it must never reach a new order.
        if (party.Status == PartyStatus.Blocked)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_blocked", "Party is blocked and cannot be referenced."));

        if (party.Status != PartyStatus.Active)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_inactive", $"Party is '{party.Status.ToDbValue()}' and cannot be referenced."));

        var roles = party.Roles.Select(r => r.ToDbValue()).ToArray();

        if (!string.IsNullOrWhiteSpace(requiredRole) &&
            !roles.Contains(requiredRole, StringComparer.OrdinalIgnoreCase))
        {
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_role_missing", $"Party does not hold the '{requiredRole}' role."));
        }

        return Result.Success(new PartyInfo(
            party.Id, party.PartyNo, party.NameAr, party.NameEn,
            party.Status.ToDbValue(), roles));
    }

    public Task<bool> ExistsAsync(Guid partyId, CancellationToken ct = default)
        => db.Parties.AsNoTracking().AnyAsync(x => x.Id == partyId, ct);

    public async Task<PartyDirectoryItem?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Parties.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.PartyNo, x.NameAr, x.NameEn, x.Status })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return p is null ? null : new PartyDirectoryItem(p.Id, p.PartyNo, p.NameAr, p.NameEn, p.Status.ToDbValue());
    }
}
