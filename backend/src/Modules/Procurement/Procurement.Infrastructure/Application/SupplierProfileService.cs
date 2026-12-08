using Construction.Kernel;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence.Configurations;
using Construction.Core.Contracts.Dtos;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Application;

internal sealed class SupplierProfileService(
    ProcurementDbContext db,
    ICorePartyApiClient corePartyApi,
    IClock clock,
    IHttpContextAccessor httpContextAccessor,
    Construction.Kernel.Tenancy.ITenantContext tenantContext) : ISupplierProfileService
{
    private const int MaximumListSize = 100;

    public async Task<Result<IReadOnlyList<SupplierProfileSummary>>> ListAsync(
        string? status,
        string? query,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<SupplierProfileSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var profiles = db.SupplierProfiles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParseStatus(status, out var parsedStatus))
            {
                return Result.Failure<IReadOnlyList<SupplierProfileSummary>>(Error.Validation(
                    ProcurementErrorCodes.SupplierStatusInvalid,
                    "Supplier status must be candidate, approved, on_hold, or blocked."));
            }

            profiles = profiles.Where(profile => profile.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = $"%{query.Trim()}%";
            profiles = profiles.Where(profile =>
                EF.Functions.ILike(profile.PartyNo, pattern)
                || (profile.NameAr != null && EF.Functions.ILike(profile.NameAr, pattern))
                || (profile.NameEn != null && EF.Functions.ILike(profile.NameEn, pattern)));
        }

        var rows = await profiles
            .OrderBy(profile => profile.PartyNo)
            .Take(MaximumListSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<SupplierProfileSummary>>(rows.Select(ToSummary).ToArray());
    }

    public async Task<Result<SupplierProfileDetails>> GetAsync(
        Guid partyId,
        CancellationToken cancellationToken = default)
    {
        if (partyId == Guid.Empty)
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(
                ProcurementErrorCodes.SupplierPartyIdentityInvalid, "A valid party id is required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<SupplierProfileDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var profile = await db.SupplierProfiles.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PartyId == partyId, cancellationToken)
            .ConfigureAwait(false);
        if (profile is null)
        {
            return Result.Failure<SupplierProfileDetails>(SupplierNotFound());
        }

        var partyResult = await corePartyApi.GetPartyAsync(partyId, cancellationToken).ConfigureAwait(false);
        return partyResult.IsSuccess
            ? Result.Success(ToDetails(profile, partyResult.Value))
            : Result.Failure<SupplierProfileDetails>(partyResult.Error);
    }

    public async Task<Result<SupplierProfileDetails>> UpdateAsync(
        Guid partyId,
        UpdateSupplierProfile? request,
        CancellationToken cancellationToken = default)
    {
        if (partyId == Guid.Empty || request is null)
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(
                ProcurementErrorCodes.SupplierPartyIdentityInvalid, "A valid party id and profile body are required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<SupplierProfileDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var profile = await db.SupplierProfiles
            .SingleOrDefaultAsync(item => item.PartyId == partyId, cancellationToken)
            .ConfigureAwait(false);
        if (profile is null)
        {
            return Result.Failure<SupplierProfileDetails>(SupplierNotFound());
        }

        var partyResult = await corePartyApi.GetPartyAsync(partyId, cancellationToken).ConfigureAwait(false);
        if (partyResult.IsFailure)
        {
            return Result.Failure<SupplierProfileDetails>(partyResult.Error);
        }

        try
        {
            profile.UpdateProfile(
                request.PaymentTermsCode,
                request.CreditDays,
                request.CreditLimitAmount,
                request.DeliversToSites,
                request.LeadTimeDaysTypical,
                request.TaxRegistrationCheckedOn,
                request.Notes);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDetails(profile, partyResult.Value));
        }
        catch (DomainRuleViolation exception)
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    public async Task<Result<SupplierProfileDetails>> ChangeStatusAsync(
        Guid partyId,
        ChangeSupplierStatus? request,
        CancellationToken cancellationToken = default)
    {
        if (partyId == Guid.Empty || request is null || string.IsNullOrWhiteSpace(request.Status))
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(
                ProcurementErrorCodes.SupplierPartyIdentityInvalid, "A valid party id and status are required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<SupplierProfileDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var requestedStatus = request.Status.Trim().ToLowerInvariant();
        if (requestedStatus is not ("approved" or "on_hold" or "blocked" or "unblock"))
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(
                ProcurementErrorCodes.SupplierStatusInvalid,
                "Supplier status must be approved, on_hold, blocked, or unblock."));
        }

        if (requestedStatus is "on_hold" or "blocked"
            && string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(
                ProcurementErrorCodes.SupplierStatusReasonRequired,
                "A reason is required when putting a supplier on hold or blocking it."));
        }

        if (requestedStatus == "unblock" && string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<SupplierProfileDetails>(Error.Validation(
                ProcurementErrorCodes.SupplierStatusReasonRequired,
                "A reason is required when unblocking a supplier."));
        }

        var profile = await db.SupplierProfiles
            .SingleOrDefaultAsync(item => item.PartyId == partyId, cancellationToken)
            .ConfigureAwait(false);
        if (profile is null)
        {
            return Result.Failure<SupplierProfileDetails>(SupplierNotFound());
        }

        PartyDetail party;
        if (requestedStatus == "on_hold" || requestedStatus == "blocked")
        {
            var scope = requestedStatus == "on_hold" ? "new_orders" : "all";
            var reasonCode = string.IsNullOrWhiteSpace(request.ReasonCode)
                ? "other"
                : request.ReasonCode.Trim().ToLowerInvariant();
            var blockResult = await corePartyApi.BlockPartyAsync(
                partyId,
                new BlockPartyRequest(scope, reasonCode, request.Reason!.Trim()),
                cancellationToken).ConfigureAwait(false);
            if (blockResult.IsFailure)
            {
                return Result.Failure<SupplierProfileDetails>(blockResult.Error);
            }

            party = blockResult.Value;
            try
            {
                profile.ApplyCoreBlock(
                    scope,
                    reasonCode,
                    clock.UtcNow,
                    GetActorId(httpContextAccessor.HttpContext?.User),
                    request.Reason);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DomainRuleViolation exception)
            {
                return Result.Failure<SupplierProfileDetails>(Error.Validation(exception.Code, exception.Message));
            }
        }
        else
        {
            var partyResult = await corePartyApi.GetPartyAsync(partyId, cancellationToken).ConfigureAwait(false);
            if (partyResult.IsFailure)
            {
                return Result.Failure<SupplierProfileDetails>(partyResult.Error);
            }

            party = partyResult.Value;
            if (requestedStatus == "unblock")
            {
                var unblockResult = await corePartyApi.UnblockPartyAsync(
                    partyId, new UnblockPartyRequest(request.Reason!.Trim()), cancellationToken)
                    .ConfigureAwait(false);
                if (unblockResult.IsFailure)
                {
                    return Result.Failure<SupplierProfileDetails>(unblockResult.Error);
                }

                party = unblockResult.Value;
                profile.ApplyCoreUnblock(party.Status);
            }
            else
            {
                profile.ApplyCorePartyUpdate(party.PartyNo, party.Status);
                try
                {
                    profile.Approve();
                }
                catch (DomainRuleViolation exception)
                {
                    return Result.Failure<SupplierProfileDetails>(Error.Validation(exception.Code, exception.Message));
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success(ToDetails(profile, party));
    }

    private static Error SupplierNotFound() => Error.NotFound(
        ProcurementErrorCodes.SupplierNotFound, "The supplier profile was not found.");

    private static Guid? GetActorId(ClaimsPrincipal? user)
    {
        var value = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user?.FindFirst("sub")?.Value;
        return Guid.TryParse(value, out var actorId) && actorId != Guid.Empty ? actorId : null;
    }

    private static bool TryParseStatus(string status, out SupplierProfileStatus parsed)
    {
        var normalized = status.Trim().Replace("_", string.Empty, StringComparison.Ordinal);
        return Enum.TryParse(normalized, ignoreCase: true, out parsed)
            && Enum.IsDefined(parsed);
    }

    private static SupplierProfileSummary ToSummary(SupplierProfile profile) => new(
        profile.PartyId,
        profile.PartyNo,
        profile.NameAr,
        profile.NameEn,
        profile.CoreStatus,
        EnumStorageName.ToSnakeCase(profile.Status.ToString()));

    private static SupplierProfileDetails ToDetails(SupplierProfile profile, PartyDetail party) => new(
        party.Id,
        party.PartyNo,
        party.NameAr,
        party.NameEn,
        party.PartyKind,
        party.Status,
        EnumStorageName.ToSnakeCase(profile.Status.ToString()),
        profile.StatusReason,
        profile.PaymentTermsCode,
        profile.CreditDays,
        profile.CreditLimitAmount,
        profile.DeliversToSites,
        profile.LeadTimeDaysTypical,
        profile.TaxRegistrationCheckedOn,
        profile.BlockedAt,
        profile.BlockedBy,
        profile.Notes,
        (party.Contacts ?? []).Select(contact => new SupplierContactSummary(
            contact.Id,
            contact.FullName,
            contact.JobTitle,
            contact.ContactType,
            contact.Email,
            contact.Phone,
            contact.Language,
            contact.IsPrimary,
            contact.IsActive)).ToArray());
}
