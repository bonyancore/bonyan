using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class PartyEndpoints
{
    public static IEndpointRouteBuilder MapPartyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/parties")
            .WithTags("Core Parties")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        group.MapGet("", async (IPartyService service, string? query, string? role, CancellationToken ct) =>
        {
            var result = await service.ListAsync(new PartySearchRequest(query, role), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("ListParties");

        group.MapPost("", async (HttpContext http, IPartyService service, CreatePartyRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await service.CreateAsync(actor, request, ct);
            return result.IsSuccess
                ? CoreApiIfMatch.CreatedWithETag(http, $"/api/v1/core/parties/{result.Value.Id}", result.Value, result.Value.RowVersion)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyCreate).WithName("CreateParty");

        group.MapGet("/{id:guid}", async (HttpContext http, IPartyService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct);
            return result.IsSuccess ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("GetParty");

        group.MapPatch("/{id:guid}", async (HttpContext http, IPartyService service, IIfMatchAccessor match, Guid id, UpdatePartyRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            if (!CoreApiIfMatch.TryValidate(match, out var version, out var error)) return error!;
            var result = await service.UpdateAsync(id, actor, request, version, ct);
            return result.IsSuccess ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyManage).WithIfMatchRequired().WithName("UpdateParty");

        group.MapPost("/{id:guid}/approve", async (HttpContext h, IPartyService s, IIfMatchAccessor m, Guid id, CancellationToken ct) =>
            await Lifecycle(h, s, m, id, (actor, version) => s.ApproveAsync(id, actor, version, ct))).RequireAuthorization(CorePermissions.PartyApprove).WithIfMatchRequired().WithName("ApproveParty");
        group.MapPost("/{id:guid}/reject", async (HttpContext h, IPartyService s, IIfMatchAccessor m, Guid id, PartyReasonRequest request, CancellationToken ct) =>
            await Lifecycle(h, s, m, id, (actor, version) => s.RejectAsync(id, actor, request.Reason, version, ct))).RequireAuthorization(CorePermissions.PartyApprove).WithIfMatchRequired().WithName("RejectParty");
        group.MapPost("/{id:guid}/block", async (HttpContext h, IPartyService s, IIfMatchAccessor m, Guid id, BlockPartyRequest request, CancellationToken ct) =>
            await Lifecycle(h, s, m, id, (actor, version) => s.BlockAsync(id, actor, request, version, ct))).RequireAuthorization(CorePermissions.PartyBlock).WithIfMatchRequired().WithName("BlockParty");
        group.MapPost("/{id:guid}/unblock", async (HttpContext h, IPartyService s, IIfMatchAccessor m, IAuthorizationService auth, Guid id, PartyReasonRequest request, CancellationToken ct) =>
        {
            var sensitive = await s.GetAsync(id, ct);
            if (!sensitive.IsSuccess) return FromError(sensitive.Error);
            if (sensitive.Value.BlockReasonCode == "fraud_suspected")
            {
                var authorized = await auth.AuthorizeAsync(h.User, CorePermissions.PartyUnblockOwnerExecutive);
                if (!authorized.Succeeded) return Results.Forbid();
            }
            return await Lifecycle(h, s, m, id, (actor, version) => s.UnblockAsync(id, actor, request.Reason, version, ct));
        }).RequireAuthorization(CorePermissions.PartyUnblock).WithIfMatchRequired().WithName("UnblockParty");
        group.MapPost("/{id:guid}/deactivate", async (HttpContext h, IPartyService s, IIfMatchAccessor m, Guid id, CancellationToken ct) =>
            await Lifecycle(h, s, m, id, (actor, version) => s.DeactivateAsync(id, actor, version, ct))).RequireAuthorization(CorePermissions.PartyManage).WithIfMatchRequired().WithName("DeactivateParty");
        group.MapPost("/{id:guid}/reactivate", async (HttpContext h, IPartyService s, IIfMatchAccessor m, Guid id, CancellationToken ct) =>
            await Lifecycle(h, s, m, id, (actor, version) => s.ReactivateAsync(id, actor, version, ct))).RequireAuthorization(CorePermissions.PartyManage).WithIfMatchRequired().WithName("ReactivateParty");

        group.MapPost("/{id:guid}/roles", async (IPartyService s, Guid id, AddPartyRoleRequest request, CancellationToken ct) =>
            PartyResult(await s.AddRoleAsync(id, request.Role, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("AddPartyRole");
        group.MapDelete("/{id:guid}/roles/{roleId:guid}", async (IPartyService s, Guid id, Guid roleId, CancellationToken ct) =>
            PartyResult(await s.RemoveRoleAsync(id, roleId, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("RemovePartyRole");

        group.MapPost("/{id:guid}/identifiers", async (IPartyService s, Guid id, CreatePartyIdentifierRequest request, CancellationToken ct) =>
            PartyResult(await s.AddIdentifierAsync(id, request, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("AddPartyIdentifier");
        group.MapPatch("/{id:guid}/identifiers/{identifierId:guid}", async (IPartyService s, Guid id, Guid identifierId, UpdatePartyIdentifierRequest request, CancellationToken ct) =>
            PartyResult(await s.UpdateIdentifierAsync(id, identifierId, request, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("UpdatePartyIdentifier");
        group.MapDelete("/{id:guid}/identifiers/{identifierId:guid}", async (IPartyService s, Guid id, Guid identifierId, CancellationToken ct) =>
            PartyResult(await s.RemoveIdentifierAsync(id, identifierId, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("RemovePartyIdentifier");

        group.MapPost("/{id:guid}/contacts", async (IPartyService s, Guid id, AddPartyContactRequest request, CancellationToken ct) =>
            PartyResult(await s.AddContactAsync(id, request, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("AddPartyContact");
        group.MapPatch("/{id:guid}/contacts/{contactId:guid}", async (IPartyService s, Guid id, Guid contactId, UpdatePartyContactRequest request, CancellationToken ct) =>
            PartyResult(await s.UpdateContactAsync(id, contactId, request, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("UpdatePartyContact");
        group.MapPost("/{id:guid}/contacts/{contactId:guid}/deactivate", async (IPartyService s, Guid id, Guid contactId, CancellationToken ct) =>
            PartyResult(await s.DeactivateContactAsync(id, contactId, ct))).RequireAuthorization(CorePermissions.PartyManage).WithName("DeactivatePartyContact");

        // ---- Bank accounts (Phase B) ----
        group.MapGet("/{id:guid}/bank-accounts", async (IPartyBankAccountService s, Guid id, CancellationToken ct) =>
        {
            var result = await s.ListAsync(id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("ListPartyBankAccounts");

        group.MapPost("/{id:guid}/bank-accounts", async (HttpContext http, IPartyBankAccountService s, Guid id, AddPartyBankAccountRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await s.AddAsync(id, actor, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/core/parties/{id}/bank-accounts/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyBankAccountManage).WithName("AddPartyBankAccount");

        group.MapPost("/{id:guid}/bank-accounts/{accountId:guid}/verify", async (HttpContext http, IPartyBankAccountService s, Guid id, Guid accountId, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await s.VerifyAsync(id, accountId, actor, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyBankAccountVerify).WithName("VerifyPartyBankAccount");

        group.MapPost("/{id:guid}/bank-accounts/{accountId:guid}/reject", async (HttpContext http, IPartyBankAccountService s, Guid id, Guid accountId, RejectPartyBankAccountRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await s.RejectAsync(id, accountId, actor, request.Reason, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyBankAccountVerify).WithName("RejectPartyBankAccount");

        group.MapPost("/{id:guid}/bank-accounts/{accountId:guid}/supersede", async (HttpContext http, IPartyBankAccountService s, Guid id, Guid accountId, SupersedePartyBankAccountRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await s.SupersedeAsync(id, accountId, actor, request.ReplacementAccountId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyBankAccountManage).WithName("SupersedePartyBankAccount");

        // ---- Duplicates and merge (Phase C) ----
        group.MapGet("/{id:guid}/duplicates", async (IPartyMergeService s, Guid id, CancellationToken ct) =>
        {
            var result = await s.ListCandidatesAsync(id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("ListPartyDuplicates");

        group.MapPost("/duplicates/{candidateId:guid}/review", async (HttpContext http, IPartyMergeService s, Guid candidateId, ReviewPartyDuplicateRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await s.ReviewAsync(candidateId, actor, request.Decision, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyMerge).WithName("ReviewPartyDuplicate");

        group.MapPost("/{id:guid}/merge", async (HttpContext http, IPartyMergeService s, Guid id, MergePartyRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await s.MergeAsync(id, actor, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyMerge).WithName("MergeParty");

        // Append-only merge audit trail (plan §51). Answers "where did this party go?".
        group.MapGet("/merge-log", async (IPartyMergeService s, Guid? partyId, CancellationToken ct) =>
        {
            var result = await s.ListMergeLogAsync(partyId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("ListPartyMergeLog");

        // Name-similarity detection. Identifier and bank-account duplicates are already rejected
        // by unique constraints, so similarity over the normalised name is what can be detected.
        group.MapPost("/duplicates/scan", async (HttpContext http, IPartyDuplicateDetector d, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await d.ScanAsync(actor, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyMerge).WithName("ScanPartyDuplicates");

        group.MapPost("/{id:guid}/duplicates/detect", async (HttpContext http, IPartyDuplicateDetector d, Guid id, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await d.DetectForPartyAsync(id, actor, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyMerge).WithName("DetectPartyDuplicates");

        return endpoints;
    }

    private static async Task<IResult> Lifecycle(HttpContext http, IPartyService service, IIfMatchAccessor match, Guid id,
        Func<Guid, uint?, Task<Construction.Kernel.Result<PartyDetail>>> action)
    {
        if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
        if (!CoreApiIfMatch.TryValidate(match, out var version, out var error)) return error!;
        var result = await action(actor, version);
        return result.IsSuccess ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion) : FromError(result.Error);
    }

    private static IResult PartyResult(Construction.Kernel.Result<PartyDetail> result) => result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
