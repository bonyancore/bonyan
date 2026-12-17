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
        var currentId = partyId;
        Party? party = null;
        for (var hop = 0; hop < 5; hop++)
        {
            party = await db.Parties.AsNoTracking()
                .Include(p => p.Roles)
                .SingleOrDefaultAsync(p => p.Id == currentId, ct).ConfigureAwait(false);
            if (party is null || party.Status != PartyStatus.Merged || party.MergedIntoId is not { } targetId)
                break;
            currentId = targetId;
        }

        if (party is null)
            return Result.Failure<PartyInfo>(Error.NotFound(
                "core.party_not_found", "Party not found."));

        if (party.Status == PartyStatus.Blocked)
            return Result.Failure<PartyInfo>(Error.Validation(
                "core.party_blocked", "Party is blocked."));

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

    public async Task<bool> IsBlockedAsync(Guid partyId, string scope, CancellationToken ct = default)
    {
        var requested = PartyEnumExtensions.ParseBlockScope(scope);
        var party = await db.Parties.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == partyId, ct).ConfigureAwait(false);

        return party is { Status: PartyStatus.Blocked }
            && (requested == BlockScope.NewOrders || party.BlockScopeValue == BlockScope.All);
    }

    public async Task<PartyBankAccountInfo?> GetPrimaryBankAccountAsync(
        Guid partyId, string currency, CancellationToken ct = default)
    {
        var requested = (currency ?? string.Empty).Trim();
        var primaries = await db.PartyBankAccounts.AsNoTracking()
            .Where(a => a.PartyId == partyId && a.IsPrimary && a.Status == BankAccountStatus.Verified)
            .ToListAsync(ct).ConfigureAwait(false);

        var account = primaries.Find(a => string.Equals(a.Currency, requested, StringComparison.OrdinalIgnoreCase));
        return account is null
            ? null
            : new PartyBankAccountInfo(account.Id, account.PartyId, account.BankName, account.AccountName,
                account.Iban, account.Swift, account.Currency);
    }
}
