using System.Globalization;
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

internal sealed class PartyService(
    CoreDbContext db,
    ICorePlatformGateway platform,
    IOutbox outbox,
    ITenantContext tenant,
    IPartyDuplicateService duplicates,
    bool requiresReview = true,
    IClock? clock = null) : IPartyService
{
    // ---------------------------------------------------------------- create
    // 1. party_no from PLT-206 (series PTY)  2. normalized_name  3. hard block on a repeated identifier
    // 4. Party.Create  5. roles / identifiers / contacts  6. tx -> SaveChanges -> outbox -> commit
    public async Task<Result<PartyDetail>> CreateAsync(
        Guid actorId, CreatePartyRequest request, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail<PartyDetail>(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant) return NoTenant<PartyDetail>();
        if (!TryParse(request.PartyKind, PartyEnumExtensions.ParsePartyKind, out var kind))
            return Fail<PartyDetail>(CoreErrorCodes.PartyTypeInvalid, "Unknown party kind.");
        if (string.IsNullOrWhiteSpace(request.CountryCode))
            return Fail<PartyDetail>("core.party_country_required", "Country code is required.");
        if (string.IsNullOrWhiteSpace(request.NameAr) && string.IsNullOrWhiteSpace(request.NameEn))
            return Fail<PartyDetail>(CoreErrorCodes.PartyNameRequired, "Arabic or English party name is required.");

        // Parse every child first so a bad value fails before any number is consumed.
        var roles = new List<PartyRoleType>();
        foreach (var r in request.Roles ?? [])
        {
            if (!TryParse(r, PartyEnumExtensions.ParsePartyRole, out var role))
                return Fail<PartyDetail>("core.party_role_invalid", $"Unknown role '{r}'.");
            if (!roles.Contains(role)) roles.Add(role);
        }

        var identifiers = new List<(IdentifierType Type, CreateIdentifierRequest Req, string Normalized)>();
        foreach (var i in request.Identifiers ?? [])
        {
            if (!TryParse(i.IdType, PartyEnumExtensions.ParseIdentifierType, out var type))
                return Fail<PartyDetail>("core.party_identifier_invalid", $"Unknown identifier type '{i.IdType}'.");
            var normalizedValue = PartyNormalization.Identifier(type, i.Value ?? "");
            if (normalizedValue.Length == 0)
                return Fail<PartyDetail>("core.party_identifier_invalid", "Identifier value is empty after normalisation.");
            identifiers.Add((type, i, normalizedValue));
        }

        var contacts = new List<(ContactType Type, CreateContactRequest Req)>();
        foreach (var c in request.Contacts ?? [])
        {
            if (!TryParse(c.ContactType, PartyEnumExtensions.ParseContactType, out var ctype))
                return Fail<PartyDetail>("core.party_contact_invalid", $"Unknown contact type '{c.ContactType}'.");
            if (!IsLanguage(c.Language))
                return Fail<PartyDetail>("core.party_contact_invalid", "Language must be 'ar' or 'en'.");
            contacts.Add((ctype, c));
        }

        // Step 3: hard block on a repeated identifier (core.party_duplicate_identifier).
        var clash = await FindIdentifierHolderAsync(identifiers.Select(x => (x.Type, x.Normalized)).ToList(), ct).ConfigureAwait(false);
        if (clash is not null) return IdentifierClash<PartyDetail>(clash.Value.PartyNo);

        var normalizedName = PartyNormalization.Name(request.NameAr ?? request.NameEn!);
        if (normalizedName.Length == 0) normalizedName = (request.NameAr ?? request.NameEn!).Trim().ToLowerInvariant();

        var effectiveRequiresReview = await db.CompanySettings
            .AsNoTracking()
            .Select(s => (bool?)s.PartyReviewRequired)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) ?? requiresReview;

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.CreateVersion7();
            var partyNo = await platform.AllocatePartyNumberAsync(
                db.Database.GetDbConnection(), tx.GetDbTransaction(), id, ct).ConfigureAwait(false);

            var party = Party.Create(id, tenant.Current, partyNo, kind, normalizedName,
                request.CountryCode.Trim().ToUpperInvariant(), effectiveRequiresReview,
                request.NameAr, request.NameEn, request.LegalName, request.City, request.Governorate,
                request.Address, request.Website, request.DefaultCurrency?.ToUpperInvariant(),
                request.PaymentTermsDays, null, request.Notes);
            party.CreatedBy = actorId; // separation of duties on approve compares against it
            db.Parties.Add(party);

            foreach (var role in roles)
                party.Roles.Add(PartyRole.Create(Guid.CreateVersion7(), tenant.Current, id, role, qualificationEnabled: true));
            foreach (var (type, req, normalized) in identifiers)
                party.Identifiers.Add(PartyIdentifier.Create(Guid.CreateVersion7(), tenant.Current, id, type,
                    req.Value, normalized, req.IssuedBy, req.ValidTo));

            var primarySeen = false;
            foreach (var (ctype, req) in contacts)
            {
                var primary = req.IsPrimary && !primarySeen;
                primarySeen |= primary;
                party.Contacts.Add(PartyContact.Create(Guid.CreateVersion7(), tenant.Current, id, req.FullName, ctype,
                    primary, req.JobTitle, req.Email, req.Phone, null, req.Language));
            }

            outbox.Publish(new PartyCreatedV1(party.Id, party.PartyNo, party.NameAr, party.NameEn,
                party.PartyKind.ToDbValue(), party.Status.ToDbValue(),
                roles.Select(r => r.ToDbValue()).ToArray()), actorId: actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            // Soft duplicate detection (BR-COR-25): a failure must not undo a committed create.
            try { await duplicates.DetectForPartyAsync(party.Id, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _ = ex; }

            return Result.Success(ToDetail(party));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<PartyDetail>(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<PartyDetail>(Error.Conflict("core.party_duplicate_identifier",
                "An identifier of this party is already registered to another party."));
        }
    }

    // ------------------------------------------------------------------ read
    public async Task<Result<PartyDetail>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var party = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        return party is null ? NotFound<PartyDetail>() : Result.Success(ToDetail(party));
    }

    public async Task<Result<IReadOnlyList<PartySummary>>> ListAsync(
        string? status = null, string? role = null, string? q = null, CancellationToken ct = default)
    {
        var query = db.Parties.AsNoTracking().Include(x => x.Roles).AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParse(status, PartyEnumExtensions.ParsePartyStatus, out var s))
                return Fail<IReadOnlyList<PartySummary>>(CoreErrorCodes.PartyTypeInvalid, "Unknown party status.");
            query = query.Where(x => x.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            if (!TryParse(role, PartyEnumExtensions.ParsePartyRole, out var r))
                return Fail<IReadOnlyList<PartySummary>>("core.party_role_invalid", "Unknown role.");
            query = query.Where(x => x.Roles.Any(y => y.Role == r));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = PartyNormalization.Name(q);
            var raw = q.Trim();
            query = query.Where(x => x.NormalizedName.Contains(term) || x.PartyNo.Contains(raw));
        }

        var rows = await query.OrderBy(x => x.PartyNo).Take(200).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<PartySummary>>(rows.Select(ToSummary).ToList());
    }

    // ---------------------------------------------------------------- update
    public Task<Result<PartyDetail>> UpdateAsync(
        Guid id, Guid actorId, UpdatePartyRequest request, CancellationToken ct = default)
        => UpdateAsync(id, actorId, request, null, ct);

    public Task<Result<PartyDetail>> UpdateAsync(
        Guid id, Guid actorId, UpdatePartyRequest request, uint? expectedRowVersion, CancellationToken ct = default)
        => Mutate(id, expectedRowVersion, actorId, (p, _) =>
        {
            var nameAr = request.NameAr ?? p.NameAr;
            var nameEn = request.NameEn ?? p.NameEn;
            var normalized = PartyNormalization.Name(nameAr ?? nameEn ?? "");
            if (normalized.Length == 0) normalized = (nameAr ?? nameEn ?? "").Trim().ToLowerInvariant();
            p.UpdateDetails(nameAr, nameEn, request.LegalName ?? p.LegalName, normalized,
                request.City ?? p.City, request.Governorate ?? p.Governorate, request.Address ?? p.Address,
                request.Website ?? p.Website, request.DefaultCurrency?.ToUpperInvariant() ?? p.DefaultCurrency,
                request.PaymentTermsDays ?? p.PaymentTermsDays,
                request.CreditLimitAmount ?? p.CreditLimitAmount, request.Notes ?? p.Notes);
            return Updated(p);
        }, ct);

    // ----------------------------------------------------------- state machine
    public Task<Result<PartyDetail>> ApproveAsync(Guid id, Guid approverId, CancellationToken ct = default)
        => Mutate(id, null, approverId, (p, _) => { p.Approve(approverId); return Updated(p); }, ct);

    public Task<Result<PartyDetail>> RejectAsync(
        Guid id, Guid actorId, RejectPartyRequest request, CancellationToken ct = default)
        => Mutate(id, null, actorId, (p, _) => { p.Reject(request.Reason); return Updated(p); }, ct);

    public Task<Result<PartyDetail>> BlockAsync(
        Guid id, Guid actorId, BlockPartyRequest request, DateTimeOffset now, CancellationToken ct = default)
        => Mutate(id, null, actorId, (p, _) =>
        {
            if (!TryParse(request.Scope, PartyEnumExtensions.ParseBlockScope, out var scope))
                throw new DomainRuleViolation("core.party_block_scope_invalid");
            if (!TryParse(request.ReasonCode, PartyEnumExtensions.ParseBlockReasonCode, out var reason))
                throw new DomainRuleViolation("core.party_block_reason_required");
            p.Block(scope, reason, actorId, now);
            _.PartyBlockHistory.Add(PartyBlockHistory.Create(
                tenant.Current, p.Id, PartyBlockHistory.Block, actorId, now,
                scope.ToDbValue(), reason.ToDbValue(), request.Reason));
            return new PartyBlockedV1(p.Id, scope.ToDbValue(), reason.ToDbValue(), now);
        }, ct);

    public Task<Result<PartyDetail>> UnblockAsync(
        Guid id, Guid actorId, UnblockPartyRequest request, CancellationToken ct = default)
        => UnblockAsync(id, actorId, request, false, ct);

    public Task<Result<PartyDetail>> UnblockAsync(
        Guid id, Guid actorId, UnblockPartyRequest request, bool actorIsOwnerExecutive, CancellationToken ct = default)
        => Mutate(id, null, actorId, (p, d) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new DomainRuleViolation("core.party_block_reason_required");
            p.Unblock(actorId, actorIsOwnerExecutive);
            var at = Now();
            d.PartyBlockHistory.Add(PartyBlockHistory.Create(
                tenant.Current, p.Id, PartyBlockHistory.Unblock, actorId, at, reasonText: request.Reason));
            return new PartyUnblockedV1(p.Id, at);
        }, ct);

    public async Task<Result<PartyBlockHistoryEntry>> RequestBlockAsync(
        Guid id, Guid actorId, RequestPartyBlockRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<PartyBlockHistoryEntry>();
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Fail<PartyBlockHistoryEntry>("core.party_block_reason_required", "A reason is required.");

        var scope = default(BlockScope);
        if (request.Scope is not null && !TryParse(request.Scope, PartyEnumExtensions.ParseBlockScope, out scope))
            return Fail<PartyBlockHistoryEntry>("core.party_block_scope_invalid", "Unknown block scope.");
        var reasonCode = default(BlockReasonCode);
        if (request.ReasonCode is not null
            && !TryParse(request.ReasonCode, PartyEnumExtensions.ParseBlockReasonCode, out reasonCode))
            return Fail<PartyBlockHistoryEntry>("core.party_block_reason_required", "Unknown block reason code.");

        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (party is null) return NotFound<PartyBlockHistoryEntry>();
        if (party.Status != PartyStatus.Active)
            return Fail<PartyBlockHistoryEntry>("core.party_invalid_transition", "Only an active party can be reported.");

        var row = PartyBlockHistory.Create(
            tenant.Current, id, PartyBlockHistory.RequestBlock, actorId, Now(),
            request.Scope is null ? null : scope.ToDbValue(),
            request.ReasonCode is null ? null : reasonCode.ToDbValue(),
            request.Reason);
        db.PartyBlockHistory.Add(row);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToEntry(row));
    }

    public async Task<Result<IReadOnlyList<PartyBlockHistoryEntry>>> ListBlockHistoryAsync(
        Guid id, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<IReadOnlyList<PartyBlockHistoryEntry>>();
        if (!await db.Parties.AnyAsync(x => x.Id == id, ct).ConfigureAwait(false))
            return NotFound<IReadOnlyList<PartyBlockHistoryEntry>>();

        var rows = await db.PartyBlockHistory.AsNoTracking()
            .Where(x => x.PartyId == id).OrderByDescending(x => x.At).ThenByDescending(x => x.Id)
            .ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<PartyBlockHistoryEntry>>(rows.Select(ToEntry).ToList());
    }

    public async Task<Result<PartyScopesResponse>> GetScopesAsync(Guid id, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<PartyScopesResponse>();
        if (!await db.Parties.AnyAsync(x => x.Id == id, ct).ConfigureAwait(false))
            return NotFound<PartyScopesResponse>();

        var trades = await db.PartyScopes.AsNoTracking()
            .Where(x => x.PartyId == id && x.TradeId != null)
            .Select(x => x.TradeId!.Value)
            .ToListAsync(ct).ConfigureAwait(false);
        return Result.Success(new PartyScopesResponse(id, trades));
    }

    public async Task<Result<PartyScopesResponse>> SetTradeScopesAsync(
        Guid id, SetPartyTradeScopesRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<PartyScopesResponse>();
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (party is null) return NotFound<PartyScopesResponse>();
        if (party.Status == PartyStatus.Merged)
            return Fail<PartyScopesResponse>("core.party_already_merged", "A merged party is read-only.");

        var ids = (request.TradeIds ?? []).Distinct().ToArray();
        var known = await db.Trades.CountAsync(t => ids.Contains(t.Id), ct).ConfigureAwait(false);
        if (known != ids.Length)
            return Fail<PartyScopesResponse>(CoreErrorCodes.TradeNotFound, "Unknown trade.");

        var existing = await db.PartyScopes.Where(x => x.PartyId == id && x.TradeId != null)
            .ToListAsync(ct).ConfigureAwait(false);
        db.PartyScopes.RemoveRange(existing.Where(x => !ids.Contains(x.TradeId!.Value)));
        db.PartyScopes.AddRange(ids.Where(t => existing.All(x => x.TradeId != t))
            .Select(t => PartyScope.Create(tenant.Current, id, t, null)));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(new PartyScopesResponse(id, ids));
    }

    private DateTimeOffset Now() => (clock ?? new SystemClock(TimeProvider.System)).UtcNow;

    private static PartyBlockHistoryEntry ToEntry(PartyBlockHistory h) =>
        new(h.Id, h.Action, h.Scope, h.ReasonCode, h.ReasonText, h.ActorId, h.At);

    public Task<Result<PartyDetail>> DeactivateAsync(Guid id, CancellationToken ct = default)
        => Mutate(id, null, null, (p, _) => { p.Deactivate(); return Updated(p); }, ct);

    public Task<Result<PartyDetail>> ReactivateAsync(Guid id, CancellationToken ct = default)
        => Mutate(id, null, null, (p, _) => { p.Reactivate(); return Updated(p); }, ct);

    // ------------------------------------------------------------ sub-resources
    public Task<Result<PartyDetail>> AddRoleAsync(Guid id, AddRoleRequest request, CancellationToken ct = default)
        => Mutate(id, null, null, (p, d) =>
        {
            if (!TryParse(request.Role, PartyEnumExtensions.ParsePartyRole, out var role))
                throw new DomainRuleViolation("core.party_role_invalid");
            if (p.Roles.Any(x => x.Role == role)) throw new DomainRuleViolation("core.party_role_duplicate");
            d.PartyRoles.Add(PartyRole.Create(Guid.CreateVersion7(), tenant.Current, p.Id, role, qualificationEnabled: true));
            return Updated(p);
        }, ct);

    public Task<Result<PartyDetail>> RemoveRoleAsync(Guid id, Guid roleId, CancellationToken ct = default)
        => Mutate(id, null, null, (p, d) =>
        {
            var role = p.Roles.SingleOrDefault(x => x.Id == roleId) ?? throw new DomainRuleViolation("core.party_role_not_found");
            d.PartyRoles.Remove(role);
            return Updated(p);
        }, ct);

    public Task<Result<PartyDetail>> AddIdentifierAsync(Guid id, CreateIdentifierRequest request, CancellationToken ct = default)
        => Mutate(id, null, null, (p, d) =>
        {
            if (!TryParse(request.IdType, PartyEnumExtensions.ParseIdentifierType, out var type))
                throw new DomainRuleViolation("core.party_identifier_invalid");
            var normalized = PartyNormalization.Identifier(type, request.Value ?? "");
            if (normalized.Length == 0) throw new DomainRuleViolation("core.party_identifier_invalid");
            d.PartyIdentifiers.Add(PartyIdentifier.Create(Guid.CreateVersion7(), tenant.Current, p.Id, type,
                request.Value!, normalized, request.IssuedBy, request.ValidTo));
            return Updated(p);
        }, ct);

    public Task<Result<PartyDetail>> UpdateIdentifierAsync(
        Guid id, Guid identifierId, UpdateIdentifierRequest request, CancellationToken ct = default)
        => Mutate(id, null, null, (p, _) =>
        {
            var item = p.Identifiers.SingleOrDefault(x => x.Id == identifierId)
                ?? throw new DomainRuleViolation("core.party_identifier_not_found");
            var type = item.IdType;
            if (request.IdType is not null && !TryParse(request.IdType, PartyEnumExtensions.ParseIdentifierType, out type))
                throw new DomainRuleViolation("core.party_identifier_invalid");
            var value = request.Value ?? item.Value;
            var normalized = PartyNormalization.Identifier(type, value);
            if (normalized.Length == 0) throw new DomainRuleViolation("core.party_identifier_invalid");
            item.Update(type, value, normalized, request.IssuedBy ?? item.IssuedBy, request.ValidTo ?? item.ValidTo);
            return Updated(p);
        }, ct);

    public Task<Result<PartyDetail>> AddContactAsync(Guid id, CreateContactRequest request, CancellationToken ct = default)
        => Mutate(id, null, null, (p, d) =>
        {
            if (!TryParse(request.ContactType, PartyEnumExtensions.ParseContactType, out var type))
                throw new DomainRuleViolation("core.party_contact_invalid");
            if (!IsLanguage(request.Language)) throw new DomainRuleViolation("core.party_contact_invalid");
            if (request.IsPrimary) foreach (var other in p.Contacts) other.ClearPrimary();
            d.PartyContacts.Add(PartyContact.Create(Guid.CreateVersion7(), tenant.Current, p.Id, request.FullName,
                type, request.IsPrimary, request.JobTitle, request.Email, request.Phone, null, request.Language));
            return Updated(p);
        }, ct);

    public Task<Result<PartyDetail>> UpdateContactAsync(
        Guid id, Guid contactId, UpdateContactRequest request, CancellationToken ct = default)
        => Mutate(id, null, null, (p, _) =>
        {
            var item = p.Contacts.SingleOrDefault(x => x.Id == contactId)
                ?? throw new DomainRuleViolation("core.party_contact_not_found");
            var type = item.ContactType;
            if (request.ContactType is not null && !TryParse(request.ContactType, PartyEnumExtensions.ParseContactType, out type))
                throw new DomainRuleViolation("core.party_contact_invalid");
            var language = request.Language ?? item.Language;
            if (!IsLanguage(language)) throw new DomainRuleViolation("core.party_contact_invalid");
            item.Update(request.FullName ?? item.FullName, type, request.JobTitle ?? item.JobTitle,
                request.Email ?? item.Email, request.Phone ?? item.Phone,
                request.WhatsappPhone ?? item.WhatsappPhone, language);
            return Updated(p);
        }, ct);

    public Task<Result<PartyDetail>> DeactivateContactAsync(Guid id, Guid contactId, CancellationToken ct = default)
        => Mutate(id, null, null, (p, _) =>
        {
            var item = p.Contacts.SingleOrDefault(x => x.Id == contactId)
                ?? throw new DomainRuleViolation("core.party_contact_not_found");
            item.Deactivate();
            return Updated(p);
        }, ct);

    // ----------------------------------------------------------------- plumbing
    /// <summary>One transaction per operation: load -> mutate -> SaveChanges -> outbox -> commit.</summary>
    private async Task<Result<PartyDetail>> Mutate(
        Guid id, uint? expectedRowVersion, Guid? actorId,
        Func<Party, CoreDbContext, IIntegrationEvent> action, CancellationToken ct)
    {
        if (!tenant.HasTenant) return NoTenant<PartyDetail>();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var party = await Query().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
            if (party is null) return NotFound<PartyDetail>();
            if (expectedRowVersion.HasValue && party.RowVersion != expectedRowVersion.Value)
                return Result.Failure<PartyDetail>(Error.PreconditionFailed(
                    "concurrency.precondition_failed", "Party changed; refresh and retry."));
            if (party.Status == PartyStatus.Merged)
                return Fail<PartyDetail>("core.party_already_merged", "A merged party is read-only.");

            var before = Snapshot(party);
            var evt = action(party, db);
            if (evt is PartyUpdatedV1 partyUpdated)
            {
                evt = partyUpdated with { ChangedFields = Diff(before, Snapshot(party)) };
            }
            // The generic Publish reads the [EventType] attribute from the concrete type, so dispatch on it.
            switch (evt)
            {
                case PartyBlockedV1 blocked: outbox.Publish(blocked, actorId: actorId); break;
                case PartyUnblockedV1 unblocked: outbox.Publish(unblocked, actorId: actorId); break;
                case PartyUpdatedV1 updated: outbox.Publish(updated, actorId: actorId); break;
                default: throw new InvalidOperationException($"Unexpected party event {evt.GetType().Name}.");
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            // Re-read so the response carries the new xmin and the children that were just added/removed.
            db.ChangeTracker.Clear();
            var fresh = await Query().AsNoTracking().SingleAsync(x => x.Id == id, ct).ConfigureAwait(false);
            return Result.Success(ToDetail(fresh));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<PartyDetail>(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<PartyDetail>(Error.PreconditionFailed(
                "concurrency.precondition_failed", "Party changed; refresh and retry."));
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<PartyDetail>(Error.Conflict("core.party_duplicate_identifier",
                "This value is already registered (identifier, role or party number)."));
        }
    }

    private IQueryable<Party> Query() =>
        db.Parties.Include(x => x.Roles).Include(x => x.Identifiers).Include(x => x.Contacts);

    private static PartyUpdatedV1 Updated(Party p) => new(
        p.Id, p.PartyNo, p.Status.ToDbValue(),
        Roles: [.. p.Roles.Select(r => r.Role.ToDbValue()).Distinct().Order(StringComparer.Ordinal)],
        QualificationStatuses: [.. p.Roles.Select(r => r.QualificationStatus.ToDbValue()).Distinct().Order(StringComparer.Ordinal)]);

    /// <summary>What a party looked like before an edit, so the event can say what changed.</summary>
    private static Dictionary<string, string?> Snapshot(Party p) => new(StringComparer.Ordinal)
    {
        ["nameAr"] = p.NameAr,
        ["nameEn"] = p.NameEn,
        ["legalName"] = p.LegalName,
        ["city"] = p.City,
        ["governorate"] = p.Governorate,
        ["address"] = p.Address,
        ["website"] = p.Website,
        ["defaultCurrency"] = p.DefaultCurrency,
        ["paymentTermsDays"] = p.PaymentTermsDays?.ToString(CultureInfo.InvariantCulture),
        ["creditLimitAmount"] = p.CreditLimitAmount?.ToString(CultureInfo.InvariantCulture),
        ["notes"] = p.Notes,
        ["status"] = p.Status.ToDbValue(),
        ["roles"] = string.Join('|', p.Roles.Select(r => r.Role.ToDbValue()).Order(StringComparer.Ordinal)),
        ["qualificationStatuses"] = string.Join('|', p.Roles.Select(r => r.QualificationStatus.ToDbValue()).Order(StringComparer.Ordinal))
    };

    private static string[] Diff(Dictionary<string, string?> before, Dictionary<string, string?> after) =>
        [.. after.Keys
            .Where(key => !before.TryGetValue(key, out var old) || !string.Equals(old, after[key], StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];

    private async Task<(string PartyNo, Guid PartyId)?> FindIdentifierHolderAsync(
        List<(IdentifierType Type, string Normalized)> wanted, CancellationToken ct)
    {
        foreach (var (type, normalized) in wanted)
        {
            var holder = await db.PartyIdentifiers.AsNoTracking()
                .Where(i => i.IdType == type && i.NormalizedValue == normalized)
                .Join(db.Parties, i => i.PartyId, p => p.Id, (i, p) => new { p.PartyNo, p.Id })
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (holder is not null) return (holder.PartyNo, holder.Id);
        }
        return null;
    }

    private static bool TryParse<T>(string? raw, Func<string, T> parse, out T value) where T : struct, Enum
    {
        value = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try { value = parse(raw.Trim().ToLowerInvariant()); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    private static bool IsLanguage(string? v) => v is "ar" or "en";

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    private static PartySummary ToSummary(Party p) => new(
        p.Id, p.PartyNo, p.NameAr, p.NameEn, p.PartyKind.ToDbValue(), p.Status.ToDbValue(), p.CountryCode,
        p.City, p.Governorate, p.RatingScore,
        p.Roles.Select(ToRoleSummary).ToList(), p.RowVersion);

    private static PartyRoleSummary ToRoleSummary(PartyRole r) =>
        new(r.Id, r.Role.ToDbValue(), r.QualificationStatus.ToDbValue(), r.QualifiedUntil);

    private static PartyDetail ToDetail(Party p) => new(
        p.Id, p.PartyNo, p.NameAr, p.NameEn, p.LegalName, p.PartyKind.ToDbValue(), p.Status.ToDbValue(),
        p.CountryCode, p.City, p.Governorate, p.Address, p.Website, p.DefaultCurrency, p.PaymentTermsDays,
        p.BlockScopeValue?.ToDbValue(), p.BlockReasonCodeValue?.ToDbValue(), p.RatingScore, p.Notes, p.RowVersion,
        p.Roles.Select(ToRoleSummary).ToList(),
        p.Identifiers.Select(i => new IdentifierSummary(i.Id, i.IdType.ToDbValue(), i.Value, i.IssuedBy, i.ValidTo)).ToList(),
        p.Contacts.Select(c => new ContactSummary(c.Id, c.FullName, c.JobTitle, c.ContactType.ToDbValue(),
            c.Email, c.Phone, c.Language, c.IsPrimary, c.IsActive)).ToList());

    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation(code, message));
    private static Result<T> NotFound<T>() => Result.Failure<T>(Error.NotFound(CoreErrorCodes.PartyNotFound, "Party not found."));
    private static Result<T> NoTenant<T>() => Result.Failure<T>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
    private static Result<T> IdentifierClash<T>(string partyNo) => Result.Failure<T>(Error.Conflict(
        "core.party_duplicate_identifier", $"This identifier is already registered to party {partyNo}."));
}
