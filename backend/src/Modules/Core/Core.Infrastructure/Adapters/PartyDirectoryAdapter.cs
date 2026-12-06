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
        var party = await db.Parties.AsNoTracking()
            .Include(p => p.Roles)
            .SingleOrDefaultAsync(p => p.Id == partyId, ct).ConfigureAwait(false);

        if (party is null)
            return Result.Failure<PartyInfo>(Error.NotFound(
                "core.party_not_found", "Party not found."));

        if (party.Status == PartyStatus.Blocked)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_blocked", "Party is blocked."));

        // A merged party is redirected through core.merge_log (from_id -> to_id): say where it went.
        if (party.Status == PartyStatus.Merged)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_merged", $"Party was merged into {party.MergedIntoId}."));

        if (party.Status != PartyStatus.Active)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_inactive", "Party is not active."));

        var roles = party.Roles.Select(r => r.Role.ToDbValue()).ToArray();

        if (!string.IsNullOrWhiteSpace(requiredRole) &&
            !roles.Contains(requiredRole.Trim().ToLowerInvariant(), StringComparer.Ordinal))
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_role_missing", $"Party does not hold the '{requiredRole}' role."));

        return Result.Success(new PartyInfo(
            party.Id, party.PartyNo, party.NameAr, party.NameEn,
            party.Status.ToDbValue(), roles));
    }

    public async Task<bool> ExistsAsync(Guid partyId, CancellationToken ct = default)
        => await db.Parties.AnyAsync(p => p.Id == partyId, ct).ConfigureAwait(false);
}
