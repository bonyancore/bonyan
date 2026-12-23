using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Core.Infrastructure.Application;

/// <summary>
/// 107-C merge (plan §"State Machine: Merge"): select -> check -> execute -> re-point -> log -> undo grace.
/// The row of <c>from</c> stays (status = merged, merged_into_id = to) and <c>core.merge_log</c> acts as the redirect table.
/// </summary>
internal sealed class PartyMergeService(
    CoreDbContext db,
    ITenantContext tenant,
    TimeSpan undoGrace,
    IOutbox outbox,
    IEnumerable<IPartyMergeParticipant>? participants = null,
    ReferenceUsageChecker? usageChecker = null) : IPartyMergeService
{
    private readonly IPartyMergeParticipant[] _participants = participants?.ToArray() ?? [];
    public async Task<Result<MergeLogSummary>> MergeAsync(
        Guid fromPartyId, Guid actorId, MergePartyRequest request, DateTimeOffset now, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant)
            return Result.Failure<MergeLogSummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (request.KeepPartyId == fromPartyId)
            return Fail(CoreErrorCodes.PartyMergeInvalid, "A party cannot be merged into itself.");
        if (string.IsNullOrWhiteSpace(request.Reason)) return Fail("core.party_block_reason_required", "A reason is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var from = await db.Parties.SingleOrDefaultAsync(x => x.Id == fromPartyId, ct).ConfigureAwait(false);
            var to = await db.Parties.SingleOrDefaultAsync(x => x.Id == request.KeepPartyId, ct).ConfigureAwait(false);
            if (from is null || to is null)
                return Result.Failure<MergeLogSummary>(Error.NotFound(CoreErrorCodes.PartyNotFound, "Party not found."));

            // State machine: only active / inactive parties can be merged (BR-COR-28).
            if (from.Status == PartyStatus.Merged)
                return Fail(CoreErrorCodes.PartyMergeInvalid, "The party is already merged.");
            if (from.Status is not (PartyStatus.Active or PartyStatus.Inactive))
                return Fail(CoreErrorCodes.PartyMergeInvalid, "Only an active or inactive party can be merged.");
            if (to.Status is not (PartyStatus.Active or PartyStatus.Inactive))
                return Fail(CoreErrorCodes.PartyMergeInvalid, "The party to keep must be active or inactive.");

            if (from.PartyKind != to.PartyKind)
                return Fail(CoreErrorCodes.PartyMergeInvalid, "Only parties of the same kind can be merged.");

            if (usageChecker is not null)
            {
                var usage = await usageChecker.CheckAsync("party", from.Id, ct).ConfigureAwait(false);
                if (usage.IsFailure)
                {
                    return Result.Failure<MergeLogSummary>(usage.Error);
                }
            }

            var fromStatus = from.Status.ToDbValue();
            from.MarkAsMerged(to.Id);

            var projects = await db.Projects.Where(p => p.ClientPartyId == fromPartyId)
                .Select(p => p.Id).ToArrayAsync(ct).ConfigureAwait(false);
            await db.Projects.Where(p => projects.Contains(p.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ClientPartyId, to.Id), ct).ConfigureAwait(false);

            var roles = await MoveRolesAsync(from.Id, to.Id, ct).ConfigureAwait(false);
            var identifiers = await MoveIdentifiersAsync(from.Id, to.Id, ct).ConfigureAwait(false);
            var contacts = await MoveContactsAsync(from.Id, to.Id, ct).ConfigureAwait(false);
            var accounts = await MoveBankAccountsAsync(from.Id, to.Id, ct).ConfigureAwait(false);
            var scopes = await MoveScopesAsync(from.Id, to.Id, ct).ConfigureAwait(false);

            var pair = await db.PartyDuplicateCandidates
                .Where(c => c.Status == DuplicateCandidateStatus.Open &&
                            ((c.PartyAId == from.Id && c.PartyBId == to.Id) || (c.PartyAId == to.Id && c.PartyBId == from.Id)))
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var c in pair) c.MarkMerged(actorId, now);

            var counts = new Dictionary<string, int>
            {
                ["core.projects.client_party_id"] = projects.Length,
                ["core.party_roles"] = roles.Moved.Length,
                ["core.party_identifiers"] = identifiers.Length,
                ["core.party_contacts"] = contacts.Length,
                ["core.party_bank_accounts"] = accounts.Length,
                ["core.party_scopes"] = scopes.Length
            };
            var logId = Guid.CreateVersion7();
            var context = new PartyMergeContext(
                logId, from.Id, to.Id, db.Database.GetDbConnection(), tx.GetDbTransaction());
            foreach (var participant in _participants)
                counts[participant.Module] = await participant.RepointAsync(context, ct).ConfigureAwait(false);

            var log = MergeLog.Create(logId, tenant.Current.Value, "party", from.Id, to.Id,
                actorId, now, request.Reason, JsonSerializer.Serialize(counts), now + undoGrace);
            db.MergeLogs.Add(log);
            db.PartyMergeJournal.Add(PartyMergeJournal.Create(logId, tenant.Current, JsonSerializer.Serialize(
                new Snapshot(fromStatus, projects, roles.Moved, roles.Upgraded, identifiers, contacts, accounts,
                    pair.Select(c => c.Id).ToArray(), scopes))));
            await outbox.PublishAsync(new PartyMergedV1(from.Id, to.Id, log.Id), actorId: actorId, cancellationToken: ct)
                .ConfigureAwait(false);

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(log));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);

            // Spec 02 §12 has a single code for a refused merge; the domain codes stay internal.
            var code = ex.Code is "core.party_merge_self" or "core.party_already_merged"
                ? CoreErrorCodes.PartyMergeInvalid
                : ex.Code;
            return Fail(code, ex.Message);
        }
    }

    // Roles are a union; when both parties hold one, the target keeps the stronger qualification.
    private async Task<(Guid[] Moved, RoleBefore[] Upgraded)> MoveRolesAsync(Guid fromId, Guid toId, CancellationToken ct)
    {
        var rows = await db.PartyRoles.Where(r => r.PartyId == fromId || r.PartyId == toId)
            .ToListAsync(ct).ConfigureAwait(false);
        var target = rows.Where(r => r.PartyId == toId).ToDictionary(r => r.Role);
        var moved = new List<Guid>();
        var upgraded = new List<RoleBefore>();
        foreach (var role in rows.Where(r => r.PartyId == fromId))
        {
            if (!target.TryGetValue(role.Role, out var existing))
            {
                role.MoveTo(toId);
                moved.Add(role.Id);
            }
            else if (Strength(role.QualificationStatus) > Strength(existing.QualificationStatus))
            {
                upgraded.Add(new RoleBefore(existing.Id, existing.QualificationStatus.ToDbValue(),
                    existing.QualifiedUntil, existing.QualifiedAt, existing.QualifiedBy));
                existing.SetQualification(
                    role.QualificationStatus, role.QualifiedUntil, role.QualifiedAt, role.QualifiedBy);
            }
        }

        return (moved.ToArray(), upgraded.ToArray());
    }

    private static int Strength(QualificationStatus status) => status switch
    {
        QualificationStatus.Approved => 4,
        QualificationStatus.Conditional => 3,
        QualificationStatus.Pending => 2,
        QualificationStatus.Expired => 1,
        _ => 0
    };

    // Scopes are a union; one the target already has stays on the merged party.
    private async Task<Guid[]> MoveScopesAsync(Guid fromId, Guid toId, CancellationToken ct)
    {
        var rows = await db.PartyScopes.Where(s => s.PartyId == fromId || s.PartyId == toId)
            .ToListAsync(ct).ConfigureAwait(false);
        var held = rows.Where(s => s.PartyId == toId)
            .Select(s => (s.TradeId, s.MaterialCategoryId)).ToHashSet();
        var moved = rows.Where(s => s.PartyId == fromId && !held.Contains((s.TradeId, s.MaterialCategoryId)))
            .ToList();
        foreach (var scope in moved) scope.MoveTo(toId);
        return moved.Select(s => s.Id).ToArray();
    }

    // (type, normalised value) is unique per tenant, so the two parties cannot hold the same identifier.
    private async Task<Guid[]> MoveIdentifiersAsync(Guid fromId, Guid toId, CancellationToken ct)
    {
        var rows = await db.PartyIdentifiers.Where(i => i.PartyId == fromId).ToListAsync(ct).ConfigureAwait(false);
        foreach (var row in rows) row.MoveTo(toId);
        return rows.Select(r => r.Id).ToArray();
    }

    // A contact the target already has is moved but switched off, so nothing is lost.
    private async Task<ContactBefore[]> MoveContactsAsync(Guid fromId, Guid toId, CancellationToken ct)
    {
        var rows = await db.PartyContacts.Where(c => c.PartyId == fromId || c.PartyId == toId)
            .ToListAsync(ct).ConfigureAwait(false);
        var kept = rows.Where(c => c.PartyId == toId && c.IsActive).ToList();
        var moved = new List<ContactBefore>();
        foreach (var contact in rows.Where(c => c.PartyId == fromId))
        {
            moved.Add(new ContactBefore(contact.Id, contact.IsPrimary, contact.IsActive));
            var duplicate = kept.Any(k =>
                (contact.Email is not null && string.Equals(k.Email, contact.Email, StringComparison.OrdinalIgnoreCase))
                || (contact.Phone is not null && k.Phone == contact.Phone
                    && string.Equals(k.FullName, contact.FullName, StringComparison.OrdinalIgnoreCase)));
            contact.MoveTo(toId);
            if (kept.Any(k => k.IsPrimary)) contact.ClearPrimary();
            if (duplicate) contact.DeactivateAsDuplicate();
        }

        return moved.ToArray();
    }

    // Verified accounts follow the surviving party and keep their status.
    private async Task<AccountBefore[]> MoveBankAccountsAsync(Guid fromId, Guid toId, CancellationToken ct)
    {
        var rows = await db.PartyBankAccounts.Where(a => a.PartyId == fromId || a.PartyId == toId)
            .ToListAsync(ct).ConfigureAwait(false);
        var kept = rows.Where(a => a.PartyId == toId).ToList();
        var moved = new List<AccountBefore>();
        foreach (var account in rows.Where(a => a.PartyId == fromId && a.Status == BankAccountStatus.Verified))
        {
            if (kept.Any(k => (k.Iban ?? "") == (account.Iban ?? "")
                              && (k.AccountNoHash ?? "") == (account.AccountNoHash ?? "")))
                continue;

            moved.Add(new AccountBefore(account.Id, account.IsPrimary));
            if (kept.Any(k => k.IsPrimary && k.Currency == account.Currency && k.Status == BankAccountStatus.Verified))
                account.ClearPrimary();
            account.MoveTo(toId);
        }

        return moved.ToArray();
    }

    public async Task<Result<MergeLogSummary>> UndoAsync(
        Guid mergeLogId, Guid actorId, UndoMergeRequest request, DateTimeOffset now, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant)
            return Result.Failure<MergeLogSummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (string.IsNullOrWhiteSpace(request.Reason)) return Fail("core.party_block_reason_required", "A reason is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var log = await db.MergeLogs.AsNoTracking()
            .SingleOrDefaultAsync(l => l.Id == mergeLogId && l.EntityType == "party", ct).ConfigureAwait(false);
        if (log is null)
            return Result.Failure<MergeLogSummary>(Error.NotFound(CoreErrorCodes.MergeLogNotFound, "Merge not found."));
        if (now > log.UndoUntil) return Fail(CoreErrorCodes.MergeUndoExpired, "The undo period of this merge has ended.");

        var journal = await db.PartyMergeJournal.AsNoTracking()
            .SingleOrDefaultAsync(j => j.MergeLogId == mergeLogId, ct).ConfigureAwait(false);
        if (journal is null || journal.UndoneAt is not null)
            return Fail(CoreErrorCodes.MergeUndoUnavailable, "This merge cannot be undone.");

        var from = await db.Parties.SingleOrDefaultAsync(p => p.Id == log.FromId, ct).ConfigureAwait(false);
        var to = await db.Parties.SingleOrDefaultAsync(p => p.Id == log.ToId, ct).ConfigureAwait(false);
        if (from is null || to is null || from.MergedIntoId != to.Id || to.Status == PartyStatus.Merged)
            return Fail(CoreErrorCodes.MergeUndoUnavailable, "A later merge has to be undone first.");

        // Claim the journal row first: a second undo running at the same time updates nothing.
        var claimed = await db.PartyMergeJournal
            .Where(j => j.MergeLogId == mergeLogId && j.UndoneAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.UndoneAt, now)
                .SetProperty(j => j.UndoneBy, actorId)
                .SetProperty(j => j.UndoReason, request.Reason.Trim()), ct)
            .ConfigureAwait(false);
        if (claimed != 1) return Fail(CoreErrorCodes.MergeUndoUnavailable, "This merge cannot be undone.");

        var snapshot = JsonSerializer.Deserialize<Snapshot>(journal.Snapshot)!;
        from.UndoMerge(PartyEnumExtensions.ParsePartyStatus(snapshot.FromStatus));

        // Only rows still pointing at the surviving party are moved back.
        await db.Projects.Where(p => snapshot.Projects.Contains(p.Id) && p.ClientPartyId == to.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ClientPartyId, from.Id), ct).ConfigureAwait(false);

        foreach (var role in await db.PartyRoles.Where(r => snapshot.Roles.Contains(r.Id) && r.PartyId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
            role.MoveTo(from.Id);

        var upgradedIds = snapshot.UpgradedRoles.Select(r => r.Id).ToArray();
        foreach (var role in await db.PartyRoles.Where(r => upgradedIds.Contains(r.Id))
                     .ToListAsync(ct).ConfigureAwait(false))
        {
            var before = snapshot.UpgradedRoles.Single(r => r.Id == role.Id);
            role.SetQualification(PartyEnumExtensions.ParseQualificationStatus(before.Status),
                before.Until, before.QualifiedAt, before.QualifiedBy);
        }

        foreach (var identifier in await db.PartyIdentifiers
                     .Where(i => snapshot.Identifiers.Contains(i.Id) && i.PartyId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
            identifier.MoveTo(from.Id);

        var contactIds = snapshot.Contacts.Select(c => c.Id).ToArray();
        foreach (var contact in await db.PartyContacts.Where(c => contactIds.Contains(c.Id) && c.PartyId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
        {
            var before = snapshot.Contacts.Single(c => c.Id == contact.Id);
            contact.MoveTo(from.Id);
            if (before.WasPrimary) contact.SetPrimary();
            if (before.WasActive) contact.Activate();
        }

        var accountIds = snapshot.Accounts.Select(a => a.Id).ToArray();
        foreach (var account in await db.PartyBankAccounts
                     .Where(a => accountIds.Contains(a.Id) && a.PartyId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
        {
            account.MoveTo(from.Id);
            if (snapshot.Accounts.Single(a => a.Id == account.Id).WasPrimary) account.SetPrimary();
        }

        // Merges journalled before scopes were moved have none recorded.
        var scopeIds = snapshot.Scopes ?? [];
        foreach (var scope in await db.PartyScopes.Where(s => scopeIds.Contains(s.Id) && s.PartyId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
            scope.MoveTo(from.Id);

        foreach (var candidate in await db.PartyDuplicateCandidates
                     .Where(c => snapshot.Candidates.Contains(c.Id))
                     .ToListAsync(ct).ConfigureAwait(false))
            candidate.Reopen();

        var context = new PartyMergeContext(
            log.Id, from.Id, to.Id, db.Database.GetDbConnection(), tx.GetDbTransaction());
        foreach (var participant in _participants)
            await participant.UndoAsync(context, ct).ConfigureAwait(false);

        await outbox.PublishAsync(new PartyUpdatedV1(
                from.Id, from.PartyNo, from.Status.ToDbValue(),
                ChangedFields: ["status"],
                Roles: [.. from.Roles.Select(r => r.Role.ToDbValue()).Distinct().Order(StringComparer.Ordinal)],
                QualificationStatuses: [.. from.Roles.Select(r => r.QualificationStatus.ToDbValue()).Distinct().Order(StringComparer.Ordinal)]),
            actorId: actorId, cancellationToken: ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return Result.Success(ToSummary(log));
    }

    private sealed record Snapshot(
        string FromStatus, Guid[] Projects, Guid[] Roles, RoleBefore[] UpgradedRoles, Guid[] Identifiers,
        ContactBefore[] Contacts, AccountBefore[] Accounts, Guid[] Candidates, Guid[]? Scopes = null);

    private sealed record RoleBefore(
        Guid Id, string Status, DateOnly? Until, DateTimeOffset? QualifiedAt, Guid? QualifiedBy);

    private sealed record ContactBefore(Guid Id, bool WasPrimary, bool WasActive);

    private sealed record AccountBefore(Guid Id, bool WasPrimary);

    public async Task<Result<IReadOnlyList<MergeLogSummary>>> ListLogAsync(CancellationToken ct = default)
    {
        var rows = await db.MergeLogs.AsNoTracking().OrderByDescending(x => x.MergedAt).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MergeLogSummary>>(rows.Select(ToSummary).ToList());
    }

    private static MergeLogSummary ToSummary(MergeLog l) =>
        new(l.Id, l.EntityType, l.FromId, l.ToId, l.MergedBy, l.MergedAt, l.Reason, l.RepointedCounts, l.UndoUntil);

    private static Result<MergeLogSummary> Fail(string code, string message)
        => Result.Failure<MergeLogSummary>(Error.Validation(code, message));
}
