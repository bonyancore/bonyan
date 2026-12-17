using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Core.Infrastructure.Application;

/// <summary>
/// 107-B. Account number / IBAN / SWIFT are never edited in place: a change is a new row
/// (<c>pending_verification</c>, <c>replaces_id = old</c>). The old row stays <c>verified</c> until the new one is verified (BR-COR-26).
/// </summary>
internal sealed class PartyBankAccountService(
    CoreDbContext db,
    ISecretProtector protector,
    IFileEvidenceGateway files,
    IOutbox outbox,
    ITenantContext tenant) : IPartyBankAccountService
{
    public async Task<Result<IReadOnlyList<BankAccountSummary>>> ListAsync(
        Guid partyId, bool revealAccountNo, CancellationToken ct = default)
    {
        if (!await db.Parties.AsNoTracking().AnyAsync(x => x.Id == partyId, ct).ConfigureAwait(false))
            return Result.Failure<IReadOnlyList<BankAccountSummary>>(
                Error.NotFound(CoreErrorCodes.PartyNotFound, "Party not found."));

        var rows = await db.PartyBankAccounts.AsNoTracking()
            .Where(x => x.PartyId == partyId).OrderBy(x => x.CreatedAt).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<BankAccountSummary>>(rows.Select(a => ToSummary(a, revealAccountNo)).ToList());
    }

    public async Task<Result<BankAccountSummary>> CreateAsync(
        Guid partyId, Guid actorId, CreateBankAccountRequest request, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant) return NoTenant();

        var iban = string.IsNullOrWhiteSpace(request.Iban) ? null : request.Iban.Replace(" ", "");
        var accountNo = string.IsNullOrWhiteSpace(request.AccountNo) ? null : request.AccountNo.Trim();
        if (iban is null && accountNo is null)
            return Fail("core.party_bank_account_number_required", "An account number or an IBAN is required.");
        if (string.IsNullOrWhiteSpace(request.Currency))
            return Fail("core.party_bank_currency_required", "Currency is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == partyId, ct).ConfigureAwait(false);
            if (party is null) return Result.Failure<BankAccountSummary>(Error.NotFound(CoreErrorCodes.PartyNotFound, "Party not found."));
            if (party.Status == PartyStatus.Merged) return Fail("core.party_already_merged", "A merged party is read-only.");

            if (request.BankPartyId is { } bankPartyId)
            {
                var isBank = await db.PartyRoles.AnyAsync(
                    r => r.PartyId == bankPartyId && r.Role == PartyRoleType.Bank, ct).ConfigureAwait(false);
                if (!isBank) return Fail("core.party_bank_party_invalid", "The bank party must exist and hold the 'bank' role.");
            }

            if (request.ReplacesId is { } replacesId)
            {
                var old = await db.PartyBankAccounts.AsNoTracking()
                    .SingleOrDefaultAsync(x => x.Id == replacesId && x.PartyId == partyId, ct).ConfigureAwait(false);
                if (old is null || old.Status != BankAccountStatus.Verified)
                    return Fail("core.party_bank_replaces_invalid", "Only a verified account of the same party can be replaced.");
            }

            var account = PartyBankAccount.Create(
                Guid.CreateVersion7(), tenant.Current, partyId, request.BankName, request.AccountName, request.Currency,
                request.BankPartyId, request.Branch,
                accountNo is null ? null : protector.Protect(accountNo),
                accountNo is null ? null : protector.Fingerprint(accountNo),
                iban, request.Swift, request.IsPrimary, request.ReplacesId);
            account.CreatedBy = actorId; // separation of duties on verify compares against it

            db.PartyBankAccounts.Add(account);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            // BR-COR-27: the account name should resemble the party's legal name. A warning, never an error.
            var summary = ToSummary(account, reveal: false);
            if (!AccountNameMatchesParty(request.AccountName, party))
                summary = summary with { Warnings = ["core.bank_account_name_mismatch"] };
            return Result.Success(summary);
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<BankAccountSummary>(Error.Conflict(
                "core.party_bank_account_duplicate", "This bank account already exists for the party."));
        }
    }

    public async Task<Result<BankAccountSummary>> VerifyAsync(
        Guid partyId, Guid accountId, Guid actorId, VerifyBankAccountRequest request, DateTimeOffset now,
        CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant) return NoTenant();
        if (!TryParseMethod(request.VerificationMethod, out var method))
            return Fail("core.party_bank_verification_method_required", "A verification method is required.");
        if (method is VerificationMethod.BankLetter or VerificationMethod.Document && request.EvidenceFileId is null)
            return Fail("core.party_bank_evidence_required", "This verification method needs an evidence file.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var account = await db.PartyBankAccounts.SingleOrDefaultAsync(
                x => x.Id == accountId && x.PartyId == partyId, ct).ConfigureAwait(false);
            if (account is null) return BankNotFound();

            if (request.EvidenceFileId is { } fileId)
            {
                var state = await files.GetStateAsync(
                    db.Database.GetDbConnection(), tx.GetDbTransaction(), fileId, ct).ConfigureAwait(false);
                if (state is null) return Fail("core.party_bank_evidence_not_found", "The evidence file does not exist in this tenant.");
                if (!state.IsUsableAsEvidence)
                    return Fail("core.party_bank_evidence_unusable", "The evidence file must be stored and scanned clean.");
            }

            account.Verify(actorId, now, method, request.EvidenceFileId);

            // The row being replaced becomes inactive once its replacement is verified.
            if (account.ReplacesId is { } oldId)
            {
                var old = await db.PartyBankAccounts.SingleOrDefaultAsync(x => x.Id == oldId, ct).ConfigureAwait(false);
                if (old is { Status: BankAccountStatus.Verified }) old.Deactivate();
            }

            // One verified primary per party and currency.
            if (account.IsPrimary)
            {
                var others = await db.PartyBankAccounts.Where(x =>
                    x.PartyId == partyId && x.Id != account.Id && x.IsPrimary &&
                    x.Currency == account.Currency && x.Status == BankAccountStatus.Verified).ToListAsync(ct).ConfigureAwait(false);
                foreach (var other in others) other.ClearPrimary();
            }

            outbox.Publish(new PartyBankAccountVerifiedV1(partyId, account.Id, account.Currency, account.IsPrimary), actorId: actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(account, reveal: false));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail(ex.Code, ex.Message);
        }
    }

    public Task<Result<BankAccountSummary>> RejectAsync(
        Guid partyId, Guid accountId, RejectBankAccountRequest request, CancellationToken ct = default)
        => Transition(partyId, accountId, a => a.Reject(request.Reason), ct);

    public Task<Result<BankAccountSummary>> DeactivateAsync(Guid partyId, Guid accountId, CancellationToken ct = default)
        => Transition(partyId, accountId, a => a.Deactivate(), ct, async (a, token) =>
        {
            // Plan 107-B: warn when this is the party's last verified account. The plan's second condition,
            // open payments, lives in Procurement/Cash, which Core cannot query yet, so the warning is raised
            // on the first condition alone and the caller decides.
            var otherVerified = await db.PartyBankAccounts.AnyAsync(x =>
                x.PartyId == partyId && x.Id != a.Id && x.Status == BankAccountStatus.Verified, token).ConfigureAwait(false);
            return otherVerified ? null : "core.party_bank_last_verified_account";
        });

    private async Task<Result<BankAccountSummary>> Transition(
        Guid partyId, Guid accountId, Action<PartyBankAccount> action, CancellationToken ct,
        Func<PartyBankAccount, CancellationToken, Task<string?>>? warn = null)
    {
        if (!tenant.HasTenant) return NoTenant();
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var account = await db.PartyBankAccounts.SingleOrDefaultAsync(
                x => x.Id == accountId && x.PartyId == partyId, ct).ConfigureAwait(false);
            if (account is null) return BankNotFound();
            action(account);
            var warning = warn is null ? null : await warn(account, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            var summary = ToSummary(account, reveal: false);
            return Result.Success(warning is null ? summary : summary with { Warnings = [warning] });
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail(ex.Code, ex.Message);
        }
    }

    private static bool TryParseMethod(string? raw, out VerificationMethod method)
    {
        method = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try { method = PartyEnumExtensions.ParseVerificationMethod(raw.Trim().ToLowerInvariant()); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    /// <summary>Masked as <c>******1234</c> unless the caller holds core.party.bank_view.</summary>
    private BankAccountSummary ToSummary(PartyBankAccount a, bool reveal)
    {
        string? shown = null;
        if (a.AccountNo is not null)
        {
            var clear = protector.Unprotect(a.AccountNo);
            shown = reveal ? clear : "******" + (clear.Length <= 4 ? clear : clear[^4..]);
        }
        return new BankAccountSummary(a.Id, a.BankName, a.AccountName, a.Currency, shown, a.Iban, a.Swift,
            a.IsPrimary, a.Status.ToDbValue(), a.ReplacesId);
    }

    /// <summary>
    /// BR-COR-27. Compares the normalised account name with the legal name (falling back to the party's
    /// own names when no legal name is recorded); containment either way counts as a match.
    /// </summary>
    private static bool AccountNameMatchesParty(string accountName, Party party)
    {
        var account = PartyNormalization.Name(accountName);
        if (account.Length == 0) return false;

        var candidates = !string.IsNullOrWhiteSpace(party.LegalName)
            ? new[] { party.LegalName }
            : new[] { party.NameAr, party.NameEn };

        return candidates
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => PartyNormalization.Name(n!))
            .Any(n => n.Length > 0 && (
                n.Contains(account, StringComparison.Ordinal) ||
                account.Contains(n, StringComparison.Ordinal) ||
                TrigramSimilarity(n, account) >= 0.5));
    }

    private static double TrigramSimilarity(string a, string b)
    {
        var ta = Trigrams(a);
        var tb = Trigrams(b);
        if (ta.Count == 0 || tb.Count == 0) return 0d;
        var intersection = ta.Count(t => tb.Contains(t));
        var union = ta.Count + tb.Count - intersection;
        return union == 0 ? 0d : (double)intersection / union;
    }

    private static HashSet<string> Trigrams(string s)
    {
        var padded = "  " + s + " ";
        var set = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i <= padded.Length - 3; i++)
            set.Add(padded.Substring(i, 3));
        return set;
    }

    private static Result<BankAccountSummary> Fail(string code, string message)
        => Result.Failure<BankAccountSummary>(Error.Validation(code, message));
    private static Result<BankAccountSummary> BankNotFound()
        => Result.Failure<BankAccountSummary>(Error.NotFound("core.party_bank_account_not_found", "Bank account not found."));
    private static Result<BankAccountSummary> NoTenant()
        => Result.Failure<BankAccountSummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
}
