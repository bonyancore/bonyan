using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Core.Infrastructure.Application;

internal sealed class PartyService(CoreDbContext db, ICorePlatformGateway platform, IOutbox outbox, IClock clock, ITenantContext tenant, IPartyDuplicateDetector? detector = null) : IPartyService
{
    public async Task<Result<PartySummary>> CreateAsync(Guid actor, CreatePartyRequest request, CancellationToken ct = default)
    {
        if (!ValidActor(actor)) return Failure<PartySummary>(CoreErrorCodes.PartyRequired, "A valid actor is required.");
        if (!tenant.HasTenant) return Result.Failure<PartySummary>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (!TryParse(request.PartyKind, out PartyKind kind) || !TryParse(request.InitialStatus, out PartyStatus status)) return Failure<PartySummary>(CoreErrorCodes.PartyTypeInvalid, "Unknown party kind or status.");
        if (string.IsNullOrWhiteSpace(request.NameAr) && string.IsNullOrWhiteSpace(request.NameEn)) return Failure<PartySummary>(CoreErrorCodes.PartyNameRequired, "Arabic or English party name is required.");
        if (request.PaymentTermsDays < 0 || request.CreditLimitAmount < 0) return Failure<PartySummary>("core.party_payment_terms_invalid", "Payment terms and credit limit must be non-negative.");
        var normalized = Normalize(request.NameAr ?? request.NameEn!);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.CreateVersion7(); var number = await platform.AllocatePartyNumberAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), id, ct).ConfigureAwait(false);
            var party = Party.Create(id, tenant.Current, number, kind, request.NameAr, request.NameEn, request.CountryCode, normalized, status);
            party.Update(request.NameAr, request.NameEn, request.LegalName, normalized, request.CountryCode, request.City, request.Governorate, request.Address, request.Website, request.DefaultCurrency, request.PaymentTermsDays, request.CreditLimitAmount, request.Notes);
            Stamp(party, actor); db.Parties.Add(party);
            if (request.Roles is not null) foreach (var role in request.Roles) party.AddRole(Parse<PartyRoleType>(role));
            if (request.Identifiers is not null) foreach (var item in request.Identifiers) party.AddIdentifier(Parse<PartyIdentifierType>(item.IdType), item.Value, NormalizeIdentifier(item.Value), item.IssuedBy, item.ValidTo, item.FileId);
            if (request.Contacts is not null) foreach (var item in request.Contacts) party.AddContact(item.FullName, item.JobTitle, Parse<PartyContactType>(item.ContactType), item.Email, item.Phone, item.WhatsappPhone, Parse<PartyLanguage>(item.Language), item.IsPrimary);
            outbox.Publish(new PartyCreatedV1(party.Id, party.PartyNo, party.PartyKind.ToDbValue(), party.Status.ToDbValue(), "core"), actorId: actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            // Detect duplicates for the new party right away, so the review queue fills itself
            // instead of waiting for someone to press a scan button. A failure here must not undo
            // the creation: the party exists, and detection can be re-run at any time.
            var warnings = await DetectDuplicatesSafelyAsync(party.Id, actor, ct).ConfigureAwait(false);

            return Result.Success(ToSummary(party) with { DuplicateWarnings = warnings });
        }
        catch (DomainRuleViolation ex) { await tx.RollbackAsync(ct); return Failure<PartySummary>(ex.Code, ex.Message); }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct);
            // A repeated identifier is rejected by a unique constraint. Say which party already holds it
            // instead of returning a generic conflict the user cannot act on.
            var holder = await FindIdentifierHolderAsync(request, ct).ConfigureAwait(false);
            return holder is null
                ? Failure<PartySummary>("core.party_duplicate_identifier", "Party data conflicts with an existing record.", true)
                : Failure<PartySummary>("core.party_duplicate_identifier",
                    $"This identifier is already registered to party {holder.Value.PartyNo} ({holder.Value.Name}). " +
                    "Use that record, or merge the two parties instead of creating a duplicate.", true);
        }
    }

    /// <summary>
    /// Runs duplicate detection for one party without letting a detection failure fail the caller's
    /// operation. The party is already committed at this point, so swallowing the error is correct:
    /// the scan is repeatable and the queue can be rebuilt at any time.
    /// </summary>
    /// <returns>
    /// The candidates that involve this party, so create can warn the caller that a similar party
    /// already exists. Empty when nothing similar was found or detection could not run.
    /// </returns>
    private async Task<IReadOnlyList<PartyDuplicateWarning>?> DetectDuplicatesSafelyAsync(
        Guid partyId, Guid actor, CancellationToken ct)
    {
        if (detector is null) return null;
        try
        {
            var result = await detector.DetectForPartyAsync(partyId, actor, ct).ConfigureAwait(false);
            if (result.IsFailure || result.Value.Count == 0) return null;

            // Resolve the "other" party on each candidate so the warning is actionable by name.
            var otherIds = result.Value
                .Select(c => c.PrimaryPartyId == partyId ? c.CandidatePartyId : c.PrimaryPartyId)
                .Distinct()
                .ToList();

            var others = await db.Parties.AsNoTracking()
                .Where(p => otherIds.Contains(p.Id))
                .Select(p => new { p.Id, p.PartyNo, Name = p.NameEn ?? p.NameAr })
                .ToListAsync(ct).ConfigureAwait(false);

            var byId = others.ToDictionary(o => o.Id);

            return result.Value.Select(c =>
            {
                var otherId = c.PrimaryPartyId == partyId ? c.CandidatePartyId : c.PrimaryPartyId;
                byId.TryGetValue(otherId, out var other);
                return new PartyDuplicateWarning(
                    c.Id, otherId, other?.PartyNo ?? "", other?.Name,
                    c.Score, c.ReasonCodes);
            }).ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Deliberately swallowed: creation already succeeded and must not be reported as failed.
            // The scan is repeatable, so a missed detection can be rebuilt by running it again.
            _ = ex;
            return null;
        }
    }

    /// <summary>Finds the existing party that already owns one of the requested identifiers.</summary>
    private async Task<(string PartyNo, string Name)?> FindIdentifierHolderAsync(
        CreatePartyRequest request, CancellationToken ct)
    {
        if (request.Identifiers is null || request.Identifiers.Count == 0) return null;

        var wanted = request.Identifiers
            .Select(i => new { Type = Parse<PartyIdentifierType>(i.IdType), Value = NormalizeIdentifier(i.Value) })
            .ToList();

        var types = wanted.Select(w => w.Type).Distinct().ToList();
        var values = wanted.Select(w => w.Value).Distinct().ToList();

        var rows = await db.Parties.AsNoTracking()
            .Where(p => p.Identifiers.Any(i => types.Contains(i.IdType) && values.Contains(i.NormalizedValue)))
            .Select(p => new
            {
                p.PartyNo,
                Name = p.NameEn ?? p.NameAr ?? p.PartyNo,
                Ids = p.Identifiers.Select(i => new { i.IdType, i.NormalizedValue }).ToList()
            })
            .ToListAsync(ct).ConfigureAwait(false);

        foreach (var row in rows)
        {
            foreach (var wantedId in wanted)
            {
                if (row.Ids.Any(i => i.IdType == wantedId.Type && i.NormalizedValue == wantedId.Value))
                    return (row.PartyNo, row.Name);
            }
        }

        return null;
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };
    public async Task<Result<PartyDetail>> GetAsync(Guid id,CancellationToken ct=default){var p=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);return p is null?Failure<PartyDetail>(CoreErrorCodes.PartyNotFound,"Party not found.",true):Result.Success(ToDetail(p));}
    public async Task<Result<IReadOnlyList<PartyDirectoryItem>>> ListAsync(PartySearchRequest search,CancellationToken ct=default){var q=db.Parties.AsNoTracking().AsQueryable();if(!string.IsNullOrWhiteSpace(search.Query)){var term=Normalize(search.Query);q=q.Where(p=>p.NormalizedName.Contains(term)||p.PartyNo.Contains(search.Query.Trim()));}if(!string.IsNullOrWhiteSpace(search.Role)&&TryParse(search.Role,out PartyRoleType role))q=q.Where(p=>p.Roles.Any(x=>x.Role==role));IReadOnlyList<PartyDirectoryItem> result=await q.OrderBy(p=>p.PartyNo).Take(100).Select(p=>new PartyDirectoryItem(p.Id,p.PartyNo,p.NameAr,p.NameEn,p.Status.ToDbValue())).ToListAsync(ct);return Result.Success(result);}
    public Task<Result<PartyDetail>> UpdateAsync(Guid id,Guid actor,UpdatePartyRequest r,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>{var ar=r.NameAr??p.NameAr;var en=r.NameEn??p.NameEn;p.Update(ar,en,r.LegalName??p.LegalName,Normalize(ar??en!),r.CountryCode??p.CountryCode,r.City??p.City,r.Governorate??p.Governorate,r.Address??p.Address,r.Website??p.Website,r.DefaultCurrency??p.DefaultCurrency,r.PaymentTermsDays??p.PaymentTermsDays,r.CreditLimitAmount??p.CreditLimitAmount,r.Notes??p.Notes);},ct);
    public Task<Result<PartyDetail>> ApproveAsync(Guid id,Guid actor,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>p.Approve(actor),ct);
    public Task<Result<PartyDetail>> RejectAsync(Guid id,Guid actor,string reason,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>p.Reject(reason),ct);
    public Task<Result<PartyDetail>> BlockAsync(Guid id,Guid actor,BlockPartyRequest r,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>p.Block(Parse<PartyBlockScope>(r.Scope),Parse<PartyBlockReasonCode>(r.ReasonCode),actor,clock.UtcNow.UtcDateTime),ct);
    public Task<Result<PartyDetail>> UnblockAsync(Guid id,Guid actor,string reason,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>p.Unblock(reason),ct);
    public Task<Result<PartyDetail>> DeactivateAsync(Guid id,Guid actor,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>p.Deactivate(),ct);
    public Task<Result<PartyDetail>> ReactivateAsync(Guid id,Guid actor,uint? v,CancellationToken ct=default)=>Change(id,actor,v,p=>p.Reactivate(),ct);
    public Task<Result<PartyDetail>> AddRoleAsync(Guid id,string role,CancellationToken ct=default)=>Change(id,null,null,p=>p.AddRole(Parse<PartyRoleType>(role)),ct);
    public Task<Result<PartyDetail>> RemoveRoleAsync(Guid id,Guid rid,CancellationToken ct=default)=>Change(id,null,null,p=>p.RemoveRole(rid),ct);
    public Task<Result<PartyDetail>> AddIdentifierAsync(Guid id,CreatePartyIdentifierRequest r,CancellationToken ct=default)=>Change(id,null,null,p=>p.AddIdentifier(Parse<PartyIdentifierType>(r.IdType),r.Value,NormalizeIdentifier(r.Value),r.IssuedBy,r.ValidTo,r.FileId),ct);
    public Task<Result<PartyDetail>> UpdateIdentifierAsync(Guid id,Guid cid,UpdatePartyIdentifierRequest r,CancellationToken ct=default)=>Change(id,null,null,p=>p.UpdateIdentifier(cid,Parse<PartyIdentifierType>(r.IdType),r.Value,NormalizeIdentifier(r.Value),r.IssuedBy,r.ValidTo,r.FileId),ct);
    public Task<Result<PartyDetail>> RemoveIdentifierAsync(Guid id,Guid cid,CancellationToken ct=default)=>Change(id,null,null,p=>p.RemoveIdentifier(cid),ct);
    public Task<Result<PartyDetail>> AddContactAsync(Guid id,AddPartyContactRequest r,CancellationToken ct=default)=>Change(id,null,null,p=>p.AddContact(r.FullName,r.JobTitle,Parse<PartyContactType>(r.ContactType),r.Email,r.Phone,r.WhatsappPhone,Parse<PartyLanguage>(r.Language),r.IsPrimary),ct);
    public Task<Result<PartyDetail>> UpdateContactAsync(Guid id,Guid cid,UpdatePartyContactRequest r,CancellationToken ct=default)=>Change(id,null,null,p=>p.UpdateContact(cid,r.FullName,r.JobTitle,Parse<PartyContactType>(r.ContactType),r.Email,r.Phone,r.WhatsappPhone,Parse<PartyLanguage>(r.Language),r.IsPrimary),ct);
    public Task<Result<PartyDetail>> DeactivateContactAsync(Guid id,Guid cid,CancellationToken ct=default)=>Change(id,null,null,p=>p.DeactivateContact(cid),ct);
    private async Task<Result<PartyDetail>> Change(Guid id,Guid? actor,uint? version,Action<Party> action,CancellationToken ct){if(!tenant.HasTenant)return Result.Failure<PartyDetail>(Error.Forbidden("platform.tenant_context_required","An active tenant is required."));await using var tx=await db.Database.BeginTransactionAsync(ct);var p=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(p is null)return Failure<PartyDetail>(CoreErrorCodes.PartyNotFound,"Party not found.",true);if(version.HasValue&&p.RowVersion!=version.Value)return Result.Failure<PartyDetail>(Error.PreconditionFailed("concurrency.precondition_failed","Party changed; refresh and retry."));var priorStatus=p.Status;var priorState=JsonSerializer.Serialize(ToDetail(p));try{action(p);if(actor.HasValue)Stamp(p,actor.Value);var stateChanged=priorState!=JsonSerializer.Serialize(ToDetail(p));if(p.Status!=priorStatus){if(p.Status==PartyStatus.Blocked)outbox.Publish(new PartyBlockedV1(p.Id,p.PartyNo,p.BlockScope!.Value.ToDbValue(),p.BlockReasonCode!.Value.ToDbValue(),"core"),actorId:actor);else outbox.Publish(new PartyUpdatedV1(p.Id,p.PartyNo,p.Status.ToDbValue(),"core"),actorId:actor);}else if(stateChanged)outbox.Publish(new PartyUpdatedV1(p.Id,p.PartyNo,p.Status.ToDbValue(),"core"),actorId:actor);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Result.Success(ToDetail(p));}catch(DomainRuleViolation ex){await tx.RollbackAsync(ct);return Failure<PartyDetail>(ex.Code,ex.Message);}catch(DbUpdateConcurrencyException){await tx.RollbackAsync(ct);return Result.Failure<PartyDetail>(Error.PreconditionFailed("concurrency.precondition_failed","Party changed; refresh and retry."));}catch(DbUpdateException){await tx.RollbackAsync(ct);return Failure<PartyDetail>("core.party_duplicate_identifier","Party details conflict with an existing identifier or key.",true);}}
    private IQueryable<Party> Query()=>db.Parties.Include(x=>x.Roles).Include(x=>x.Identifiers).Include(x=>x.Contacts);
    private void Stamp(Party p,Guid actor){var now=clock.UtcNow.UtcDateTime;p.CreatedBy??=actor;p.CreatedAt=p.CreatedAt==default?now:p.CreatedAt;p.UpdatedBy=actor;p.UpdatedAt=now;}
    private static PartySummary ToSummary(Party p)=>new(p.Id,p.PartyNo,p.PartyKind.ToDbValue(),p.NameAr,p.NameEn,p.Status.ToDbValue(),p.RowVersion);
    private static PartyDetail ToDetail(Party p)=>new(p.Id,p.PartyNo,p.PartyKind.ToDbValue(),p.NameAr,p.NameEn,p.LegalName,p.NormalizedName,p.Status.ToDbValue(),p.MergedIntoId,p.CountryCode,p.City,p.Governorate,p.Address,p.Website,p.DefaultCurrency,p.PaymentTermsDays,p.CreditLimitAmount,p.BlockScope?.ToDbValue(),p.BlockReasonCode?.ToDbValue(),p.BlockedAt,p.BlockedBy,p.RatingScore,p.RatingAsOf,p.Notes,p.Roles.Select(x=>new PartyRoleSummary(x.Id,x.Role.ToDbValue(),x.QualificationStatus.ToDbValue(),x.QualifiedUntil)).ToArray(),p.Identifiers.Select(x=>new PartyIdentifierSummary(x.Id,x.IdType.ToDbValue(),x.Value,x.IssuedBy,x.ValidTo,x.FileId)).ToArray(),p.Contacts.Select(x=>new PartyContactSummary(x.Id,x.FullName,x.JobTitle,x.ContactType.ToDbValue(),x.Email,x.Phone,x.WhatsappPhone,x.Language.ToDbValue(),x.IsPrimary,x.IsActive)).ToArray(),p.RowVersion);
    private static string NormalizeIdentifier(string v)=>Regex.Replace(v.Trim().ToUpperInvariant(),@"[^\p{L}\p{N}]","");
    private static string Normalize(string value){var b=new StringBuilder();foreach(var c in value.Trim().ToLowerInvariant()){var d=CharUnicodeInfo.GetDecimalDigitValue(c);b.Append(d>=0?(char)('0'+d):c);}var text=Regex.Replace(b.ToString(),@"[\p{P}\p{S}]"," ");text=Regex.Replace(text,@"(شركة|للتوريدات|\bco\b|\bltd\b|\blimited\b|\bcompany\b)"," ",RegexOptions.IgnoreCase);return string.Join(' ',text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));}
    private static bool ValidActor(Guid id)=>id!=Guid.Empty;
    private static bool TryParse<T>(string? raw,out T value)where T:struct,Enum{value=default;if(raw is null)return false;foreach(var item in Enum.GetValues<T>()){if(item.ToDbValue().Equals(raw,StringComparison.OrdinalIgnoreCase)){value=item;return true;}}return false;}
    private static T Parse<T>(string raw)where T:struct,Enum=>TryParse(raw,out T value)?value:throw Party.Rule("core.party_type_invalid");
    private static Result<T> Failure<T>(string code,string message,bool conflict=false)=>Result.Failure<T>(conflict?Error.Conflict(code,message):Error.Validation(code,message));
}
