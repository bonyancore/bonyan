using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Construction.Core.Infrastructure.Application;

internal sealed class PartyBankAccountService(
    CoreDbContext db,
    ISecretProtector protector,
    IFileEvidenceGateway files,
    IClock clock,
    ITenantContext tenant) : IPartyBankAccountService
{
    public async Task<Result<PartyBankAccountSummary>> AddAsync(
        Guid partyId, Guid actor, AddPartyBankAccountRequest request, CancellationToken ct = default)
    {
        if (actor == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant) return Result.Failure<PartyBankAccountSummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));

        // Real ISO 13616 mod-97 validation. A malformed IBAN is rejected before it can be stored.
        if (!IbanValidator.TryNormalize(request.Iban, out var normalizedIban))
            return Fail("core.party_bank_account_iban_invalid", "The IBAN failed its mod-97 check digit validation.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var party = await db.Parties.Include(x => x.BankAccounts)
                .SingleOrDefaultAsync(x => x.Id == partyId, ct).ConfigureAwait(false);
            if (party is null) return Fail(CoreErrorCodes.PartyNotFound, "Party not found.", conflict: true);

            var encrypted = protector.Protect(normalizedIban);
            var masked = IbanValidator.Mask(normalizedIban);
            var hash = protector.Fingerprint(normalizedIban);

            // A supplied evidence file must be real, in this tenant, stored and scanned clean.
            // An identifier the caller made up is rejected here rather than stored as if it were proof.
            if (request.EvidenceFileId is { } evidenceId)
            {
                var state = await files.GetStateAsync(
                    db.Database.GetDbConnection(), tx.GetDbTransaction(), evidenceId, ct).ConfigureAwait(false);

                if (state is null)
                    return Fail("core.party_bank_account_evidence_not_found",
                        "The evidence file does not exist in this tenant.");

                if (!state.IsUsableAsEvidence)
                    return Fail("core.party_bank_account_evidence_unusable",
                        $"The evidence file is not usable as proof: status '{state.Status}', scan '{state.ScanStatus}'. " +
                        "Only a stored file that passed scanning can be attached.");
            }

            var accountId = Guid.CreateVersion7();
            party.AddBankAccount(accountId, request.BankName, request.BranchName, request.AccountName,
                request.Currency, encrypted, masked, hash);

            if (request.EvidenceFileId is { } fileId) party.AttachBankAccountEvidence(accountId, fileId);

            // The owned entity carries a client-assigned key, so EF can mistake it for an existing row and
            // emit an UPDATE. Mark it Added explicitly so a new account is always inserted.
            var created = party.BankAccounts.Single(x => x.Id == accountId);
            db.Entry(created).State = EntityState.Added;

            Stamp(party, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(created));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail("core.party_bank_account_duplicate", "This bank account already exists for the tenant.", conflict: true);
        }
    }

    /// <summary>
    /// Only a real unique-constraint violation maps to a duplicate. Any other database failure must
    /// surface as itself instead of being disguised as a conflict, which would hide genuine defects.
    /// </summary>
    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    public async Task<Result<PartyBankAccountSummary>> VerifyAsync(
        Guid partyId, Guid accountId, Guid actor, CancellationToken ct = default)
        => await Mutate(partyId, accountId, actor, (p, a) => p.VerifyBankAccount(a, actor, clock.UtcNow.UtcDateTime), ct);

    public async Task<Result<PartyBankAccountSummary>> RejectAsync(
        Guid partyId, Guid accountId, Guid actor, string reason, CancellationToken ct = default)
        => await Mutate(partyId, accountId, actor, (p, a) => p.RejectBankAccount(a, reason), ct);

    public async Task<Result<PartyBankAccountSummary>> SupersedeAsync(
        Guid partyId, Guid accountId, Guid actor, Guid replacementAccountId, CancellationToken ct = default)
        => await Mutate(partyId, accountId, actor, (p, a) => p.SupersedeBankAccount(a, replacementAccountId), ct);

    public async Task<Result<IReadOnlyList<PartyBankAccountSummary>>> ListAsync(
        Guid partyId, CancellationToken ct = default)
    {
        var party = await db.Parties.AsNoTracking().Include(x => x.BankAccounts)
            .SingleOrDefaultAsync(x => x.Id == partyId, ct).ConfigureAwait(false);
        if (party is null) return FailList(CoreErrorCodes.PartyNotFound, "Party not found.", conflict: true);

        IReadOnlyList<PartyBankAccountSummary> items = party.BankAccounts
            .OrderBy(x => x.CreatedAt)
            .Select(ToSummary)
            .ToArray();
        return Result.Success(items);
    }

    private async Task<Result<PartyBankAccountSummary>> Mutate(
        Guid partyId, Guid accountId, Guid actor,
        Action<Party, Guid> action, CancellationToken ct)
    {
        if (actor == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant) return Result.Failure<PartyBankAccountSummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var party = await db.Parties.Include(x => x.BankAccounts)
                .SingleOrDefaultAsync(x => x.Id == partyId, ct).ConfigureAwait(false);
            if (party is null) return Fail(CoreErrorCodes.PartyNotFound, "Party not found.", conflict: true);

            action(party, accountId);
            Stamp(party, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(party.BankAccounts.Single(x => x.Id == accountId)));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail(ex.Code, ex.Message);
        }
    }

    private void Stamp(Party p, Guid actor)
    {
        var now = clock.UtcNow.UtcDateTime;
        p.UpdatedBy = actor;
        p.UpdatedAt = now;
        foreach (var account in p.BankAccounts)
        {
            account.CreatedBy ??= actor;
            account.CreatedAt = account.CreatedAt == default ? now : account.CreatedAt;
            account.UpdatedBy = actor;
            account.UpdatedAt = now;
        }
    }

    private static PartyBankAccountSummary ToSummary(PartyBankAccount a) => new(
        a.Id, a.BankName, a.BranchName, a.AccountName, a.Currency, a.MaskedIban, a.Status.ToDbValue(),
        a.EvidenceFileId, a.VerifiedAt, a.VerifiedBy, a.RejectionReason, a.SupersededByAccountId);

    private static Result<PartyBankAccountSummary> Fail(string code, string message, bool conflict = false)
        => Result.Failure<PartyBankAccountSummary>(conflict ? Error.Conflict(code, message) : Error.Validation(code, message));

    private static Result<IReadOnlyList<PartyBankAccountSummary>> FailList(string code, string message, bool conflict = false)
        => Result.Failure<IReadOnlyList<PartyBankAccountSummary>>(conflict ? Error.Conflict(code, message) : Error.Validation(code, message));
}

internal sealed class PartyMergeService(
    CoreDbContext db,
    IClock clock,
    ITenantContext tenant) : IPartyMergeService
{
    public async Task<Result<IReadOnlyList<PartyDuplicateCandidateSummary>>> ListCandidatesAsync(
        Guid partyId, CancellationToken ct = default)
    {
        var rows = await db.PartyDuplicateCandidates.AsNoTracking()
            .Where(x => x.PrimaryPartyId == partyId || x.CandidatePartyId == partyId)
            .OrderByDescending(x => x.Score)
            .Select(x => new PartyDuplicateCandidateSummary(
                x.Id, x.PrimaryPartyId, x.CandidatePartyId, x.Score, x.ReasonCodes,
                x.Status.ToDbValue(), x.ReviewedBy, x.ReviewedAt, x.CreatedAt))
            .ToListAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<PartyDuplicateCandidateSummary>>(rows);
    }

    public async Task<Result<IReadOnlyList<PartyMergeLogEntry>>> ListMergeLogAsync(
        Guid? partyId = null, CancellationToken ct = default)
    {
        var query = db.PartyMergeLogs.AsNoTracking();

        if (partyId is { } id)
        {
            query = query.Where(x => x.SourcePartyId == id || x.TargetPartyId == id);
        }

        var rows = await query
            .OrderByDescending(x => x.MergedAt)
            .Select(x => new PartyMergeLogEntry(
                x.Id, x.SourcePartyId, x.TargetPartyId, x.SourcePartyNo, x.TargetPartyNo,
                x.Reason, x.ReassignedProjectCount, x.ReassignedBankAccountCount,
                x.DismissedDuplicateCandidateCount, x.MergedBy, x.MergedAt))
            .ToListAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<PartyMergeLogEntry>>(rows);
    }

    public async Task<Result<PartyDuplicateCandidateSummary>> ReviewAsync(
        Guid candidateId, Guid actor, string decision, CancellationToken ct = default)
    {
        if (actor == Guid.Empty) return Fail("A valid actor is required.");

        var candidate = await db.PartyDuplicateCandidates.SingleOrDefaultAsync(x => x.Id == candidateId, ct).ConfigureAwait(false);
        if (candidate is null) return Fail("Duplicate candidate not found.", conflict: true);

        try
        {
            var now = clock.UtcNow.UtcDateTime;
            if (string.Equals(decision, "confirm", StringComparison.OrdinalIgnoreCase)) candidate.Confirm(actor, now);
            else if (string.Equals(decision, "dismiss", StringComparison.OrdinalIgnoreCase)) candidate.Dismiss(actor, now);
            else return Fail("Decision must be 'confirm' or 'dismiss'.");

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(new PartyDuplicateCandidateSummary(
                candidate.Id, candidate.PrimaryPartyId, candidate.CandidatePartyId, candidate.Score,
                candidate.ReasonCodes, candidate.Status.ToDbValue(), candidate.ReviewedBy,
                candidate.ReviewedAt, candidate.CreatedAt));
        }
        catch (DomainRuleViolation ex)
        {
            return Fail(ex.Message);
        }
    }

    /// <summary>
    /// Merges <paramref name="sourcePartyId"/> into <paramref name="targetPartyId"/>: reassigns every
    /// project whose client is the source, marks the source as merged, and appends the merge log entry.
    /// All three happen in one transaction.
    /// </summary>
    public async Task<Result<PartyMergeResult>> MergeAsync(
        Guid sourcePartyId, Guid actor, MergePartyRequest request, CancellationToken ct = default)
    {
        if (actor == Guid.Empty) return FailMerge("A valid actor is required.");
        if (!tenant.HasTenant) return Result.Failure<PartyMergeResult>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (request.TargetPartyId == Guid.Empty) return FailMerge("A merge target is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var source = await db.Parties.Include(x => x.BankAccounts)
                .SingleOrDefaultAsync(x => x.Id == sourcePartyId, ct).ConfigureAwait(false);
            var target = await db.Parties.Include(x => x.BankAccounts)
                .SingleOrDefaultAsync(x => x.Id == request.TargetPartyId, ct).ConfigureAwait(false);
            if (source is null || target is null) return FailMerge("Party not found.", conflict: true);

            // Merging into a party that is itself merged would leave the source pointing at a record
            // that no longer represents anything, and the chain would dead-end. Follow the chain to
            // the party that is still live and merge into that one instead of refusing outright.
            if (target.Status is PartyStatus.Merged)
            {
                var resolved = await ResolveMergeRootAsync(target, ct).ConfigureAwait(false);
                if (resolved is null)
                    return FailMerge(
                        $"Party {target.PartyNo} is already merged and its merge target could not be resolved. " +
                        "Pick a party that is still active.", conflict: true);

                target = await db.Parties.Include(x => x.BankAccounts)
                    .SingleAsync(x => x.Id == resolved.Value, ct).ConfigureAwait(false);
            }

            if (target.Id == source.Id) return FailMerge("A party cannot be merged into itself.", conflict: true);

            // Reassign real references that exist in this codebase today: projects point at a client party.
            var projects = await db.Projects
                .Where(p => p.ClientPartyId == sourcePartyId)
                .ToListAsync(ct).ConfigureAwait(false);

            foreach (var project in projects)
            {
                project.ReassignClient(target.Id);
            }

            // Bank accounts are payment data: they must follow the merge, not stay on the dead record.
            var movedAccounts = target.AdoptBankAccountsFrom([.. source.BankAccounts]);

            source.MarkMergedInto(target.Id);

            // Candidates that still point at either party are settled by this merge; leaving them open
            // would keep asking a reviewer to compare a party that no longer exists on its own.
            var candidates = await db.PartyDuplicateCandidates
                .Where(c => c.Status == PartyDuplicateStatus.Open &&
                            (c.PrimaryPartyId == source.Id || c.CandidatePartyId == source.Id ||
                             c.PrimaryPartyId == target.Id || c.CandidatePartyId == target.Id))
                .ToListAsync(ct).ConfigureAwait(false);

            var now = clock.UtcNow.UtcDateTime;
            foreach (var candidate in candidates) candidate.Dismiss(actor, now);

            var log = new PartyMergeLog(
                Guid.CreateVersion7(), tenant.Current, source.Id, target.Id,
                source.PartyNo, target.PartyNo, request.Reason, projects.Count, actor, now,
                movedAccounts, candidates.Count);
            db.PartyMergeLogs.Add(log);

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(new PartyMergeResult(
                source.Id, target.Id, projects.Count, movedAccounts, now));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return FailMerge(ex.Message);
        }
    }

    /// <summary>
    /// Walks the merge chain from a merged party to the party that is still live. Returns null when the
    /// chain is broken (a target that no longer exists) or loops, so the caller can refuse rather than
    /// merge into a dead end.
    /// </summary>
    private async Task<Guid?> ResolveMergeRootAsync(Party start, CancellationToken ct)
    {
        var seen = new HashSet<Guid> { start.Id };
        var current = start;

        // A merge chain is short by nature; the bound stops a corrupt cycle from spinning forever.
        for (var hop = 0; hop < 16; hop++)
        {
            if (current.Status is not PartyStatus.Merged) return current.Id;
            if (current.MergedIntoId is not { } nextId) return null;
            if (!seen.Add(nextId)) return null;

            var next = await db.Parties.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == nextId, ct).ConfigureAwait(false);
            if (next is null) return null;
            current = next;
        }

        return null;
    }

    private static Result<PartyDuplicateCandidateSummary> Fail(string message, bool conflict = false)
        => Result.Failure<PartyDuplicateCandidateSummary>(conflict ? Error.Conflict("core.party_duplicate_candidate_not_found", message) : Error.Validation("core.party_duplicate_candidate_invalid", message));

    private static Result<PartyMergeResult> FailMerge(string message, bool conflict = false)
        => Result.Failure<PartyMergeResult>(conflict ? Error.Conflict("core.party_merge_invalid", message) : Error.Validation("core.party_merge_invalid", message));
}
