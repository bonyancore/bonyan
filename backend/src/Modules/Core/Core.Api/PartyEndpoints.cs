using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Kernel;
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
    private const string OwnerExecutiveRole = "owner_executive";

    public static IEndpointRouteBuilder MapPartyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/parties")
            .WithTags("Core Parties")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // ------------------------------------------------------------------ 107-A
        group.MapGet("", async (HttpContext http, IPartyService service, IAuthorizationService auth, string? status, string? role, string? q, CancellationToken ct) =>
        {
            var result = await service.ListAsync(status, role, q, ct);
            if (!result.IsSuccess) return FromError(result.Error);
            var canSeeCosts = (await auth.AuthorizeAsync(http.User, CorePermissions.CostVisibilityView)).Succeeded
                || (await auth.AuthorizeAsync(http.User, CorePermissions.PartyManage)).Succeeded;
            var items = canSeeCosts
                ? result.Value
                : result.Value.Select(p => p with { RatingScore = null }).ToList();
            return Results.Ok(items);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("ListParties");

        group.MapPost("", async (HttpContext http, IPartyService service, IPartyDuplicateService duplicates,
            CreatePartyRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await service.CreateAsync(actor, request, ct);
            if (!result.IsSuccess) return FromError(result.Error);

            // Soft duplicate (BR-COR-25): the party is created, the caller is warned.
            var open = await duplicates.ListAsync("open", result.Value.Id, ct);
            if (open.IsSuccess && open.Value.Count > 0)
                http.Response.Headers["Warning"] =
                    $"299 core \"Possible duplicate party: {open.Value.Count} open duplicate candidate(s)\"";

            return CoreApiIfMatch.CreatedWithETag(http, $"/api/v1/core/parties/{result.Value.Id}", result.Value, result.Value.RowVersion);
        }).RequireAuthorization(CorePermissions.PartyCreate).WithName("CreateParty");

        group.MapGet("/{id:guid}", async (HttpContext http, IPartyService service, IAuthorizationService auth, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct);
            if (!result.IsSuccess) return FromError(result.Error);
            // Payment terms and rating score are commercial/cost data: hidden without cost visibility (BR-COR-38).
            var canSeeCosts = (await auth.AuthorizeAsync(http.User, CorePermissions.CostVisibilityView)).Succeeded
                || (await auth.AuthorizeAsync(http.User, CorePermissions.PartyManage)).Succeeded;
            var detail = canSeeCosts
                ? result.Value
                : result.Value with { PaymentTermsDays = null, RatingScore = null };
            return CoreApiIfMatch.OkWithETag(http, detail, detail.RowVersion);
        }).RequireAuthorization(CorePermissions.PartyView).WithName("GetParty");

        group.MapPatch("/{id:guid}", async (HttpContext http, IPartyService service, IIfMatchAccessor match,
            Guid id, UpdatePartyRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            if (!CoreApiIfMatch.TryValidate(match, out var version, out var error)) return error!;
            return Detail(http, await service.UpdateAsync(id, actor, request, version, ct));
        }).RequireAuthorization(CorePermissions.PartyManage).WithIfMatchRequired().WithName("UpdateParty");

        group.MapPost("/{id:guid}/approve", async (HttpContext http, IPartyService service, Guid id, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Detail(http, await service.ApproveAsync(id, actor, ct)))
            .RequireAuthorization(CorePermissions.PartyApprove).WithName("ApproveParty");

        group.MapPost("/{id:guid}/reject", async (HttpContext http, IPartyService service, Guid id, RejectPartyRequest request, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Detail(http, await service.RejectAsync(id, actor, request, ct)))
            .RequireAuthorization(CorePermissions.PartyApprove).WithName("RejectParty");

        group.MapPost("/{id:guid}/block", async (HttpContext http, IPartyService service, IClock clock, Guid id, BlockPartyRequest request, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Detail(http, await service.BlockAsync(id, actor, request, clock.UtcNow, ct)))
            .RequireAuthorization(CorePermissions.PartyBlock).WithName("BlockParty");

        group.MapPost("/{id:guid}/request-block", async (HttpContext http, IPartyService service, Guid id, RequestPartyBlockRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await service.RequestBlockAsync(id, actor, request, ct);
            if (result.IsSuccess) return Results.Ok(result.Value);
            var (status, problem) = result.Error.ToProblemDetails();
            return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
        })
            .RequireAuthorization(CorePermissions.PartyRequestBlock).WithName("RequestPartyBlock");

        group.MapGet("/{id:guid}/block-history", async (IPartyService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.ListBlockHistoryAsync(id, ct);
            if (result.IsSuccess) return Results.Ok(result.Value);
            var (status, problem) = result.Error.ToProblemDetails();
            return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
        })
            .RequireAuthorization(CorePermissions.PartyView).WithName("GetPartyBlockHistory");

        group.MapGet("/{id:guid}/scopes", async (IPartyService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetScopesAsync(id, ct);
            if (result.IsSuccess) return Results.Ok(result.Value);
            var (status, problem) = result.Error.ToProblemDetails();
            return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
        })
            .RequireAuthorization(CorePermissions.PartyView).WithName("GetPartyScopes");

        group.MapPut("/{id:guid}/scopes", async (IPartyService service, Guid id, SetPartyTradeScopesRequest request, CancellationToken ct) =>
        {
            var result = await service.SetTradeScopesAsync(id, request, ct);
            if (result.IsSuccess) return Results.Ok(result.Value);
            var (status, problem) = result.Error.ToProblemDetails();
            return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
        })
            .RequireAuthorization(CorePermissions.PartyManage).WithName("SetPartyScopes");

        // fraud_suspected -> owner_executive only (state machine §5); the rule itself lives in Party.Unblock.
        group.MapPost("/{id:guid}/unblock", async (HttpContext http, IPartyService service, Guid id, UnblockPartyRequest request, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor)
                ? Results.Forbid()
                : Detail(http, await service.UnblockAsync(id, actor, request, IsOwnerExecutive(http.User), ct)))
            .RequireAuthorization(CorePermissions.PartyBlock).WithName("UnblockParty");

        group.MapPost("/{id:guid}/deactivate", async (HttpContext http, IPartyService service, Guid id, CancellationToken ct) =>
            Detail(http, await service.DeactivateAsync(id, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("DeactivateParty");

        group.MapPost("/{id:guid}/reactivate", async (HttpContext http, IPartyService service, Guid id, CancellationToken ct) =>
            Detail(http, await service.ReactivateAsync(id, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("ReactivateParty");

        group.MapPost("/{id:guid}/roles", async (HttpContext http, IPartyService service, Guid id, AddRoleRequest request, CancellationToken ct) =>
            Detail(http, await service.AddRoleAsync(id, request, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("AddPartyRole");

        group.MapDelete("/{id:guid}/roles/{roleId:guid}", async (HttpContext http, IPartyService service, Guid id, Guid roleId, CancellationToken ct) =>
            Detail(http, await service.RemoveRoleAsync(id, roleId, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("RemovePartyRole");

        group.MapPost("/{id:guid}/identifiers", async (HttpContext http, IPartyService service, Guid id, CreateIdentifierRequest request, CancellationToken ct) =>
            Detail(http, await service.AddIdentifierAsync(id, request, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("AddPartyIdentifier");

        group.MapPatch("/{id:guid}/identifiers/{iid:guid}", async (HttpContext http, IPartyService service, Guid id, Guid iid, UpdateIdentifierRequest request, CancellationToken ct) =>
            Detail(http, await service.UpdateIdentifierAsync(id, iid, request, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("UpdatePartyIdentifier");

        group.MapPost("/{id:guid}/contacts", async (HttpContext http, IPartyService service, Guid id, CreateContactRequest request, CancellationToken ct) =>
            Detail(http, await service.AddContactAsync(id, request, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("AddPartyContact");

        group.MapPatch("/{id:guid}/contacts/{cid:guid}", async (HttpContext http, IPartyService service, Guid id, Guid cid, UpdateContactRequest request, CancellationToken ct) =>
            Detail(http, await service.UpdateContactAsync(id, cid, request, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("UpdatePartyContact");

        group.MapPost("/{id:guid}/contacts/{cid:guid}/deactivate", async (HttpContext http, IPartyService service, Guid id, Guid cid, CancellationToken ct) =>
            Detail(http, await service.DeactivateContactAsync(id, cid, ct)))
            .RequireAuthorization(CorePermissions.PartyManage).WithName("DeactivatePartyContact");

        // ------------------------------------------------------------------ 107-B
        group.MapGet("/{id:guid}/bank-accounts", async (HttpContext http, IPartyBankAccountService service, IAuthorizationService auth, Guid id, CancellationToken ct) =>
        {
            var reveal = (await auth.AuthorizeAsync(http.User, CorePermissions.PartyBankView)).Succeeded;
            return Respond(await service.ListAsync(id, reveal, ct));
        }).RequireAuthorization(CorePermissions.PartyView).WithName("ListPartyBankAccounts");

        group.MapPost("/{id:guid}/bank-accounts", async (HttpContext http, IPartyBankAccountService service, Guid id, CreateBankAccountRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(http.User, out var actor)) return Results.Forbid();
            var result = await service.CreateAsync(id, actor, request, ct);
            if (result.IsSuccess) AddWarningHeader(http, result.Value.Warnings);
            return result.IsSuccess
                ? Results.Created($"/api/v1/core/parties/{id}/bank-accounts/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        }).RequireAuthorization(CorePermissions.PartyManage).WithName("CreatePartyBankAccount");

        group.MapPost("/{id:guid}/bank-accounts/{bid:guid}/verify", async (HttpContext http, IPartyBankAccountService service, IClock clock, Guid id, Guid bid, VerifyBankAccountRequest request, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Respond(await service.VerifyAsync(id, bid, actor, request, clock.UtcNow, ct)))
            .RequireAuthorization(CorePermissions.PartyApprove).WithName("VerifyPartyBankAccount");

        group.MapPost("/{id:guid}/bank-accounts/{bid:guid}/reject", async (IPartyBankAccountService service, Guid id, Guid bid, RejectBankAccountRequest request, CancellationToken ct) =>
            Respond(await service.RejectAsync(id, bid, request, ct)))
            .RequireAuthorization(CorePermissions.PartyApprove).WithName("RejectPartyBankAccount");

        group.MapPost("/{id:guid}/bank-accounts/{bid:guid}/deactivate", async (HttpContext http, IPartyBankAccountService service, Guid id, Guid bid, CancellationToken ct) =>
        {
            var result = await service.DeactivateAsync(id, bid, ct);
            if (result.IsSuccess) AddWarningHeader(http, result.Value.Warnings);
            return Respond(result);
        })
            .RequireAuthorization(CorePermissions.PartyManage).WithName("DeactivatePartyBankAccount");

        // ------------------------------------------------------------------ 107-C
        group.MapPost("/{id:guid}/merge", async (HttpContext http, IPartyMergeService service, IClock clock, Guid id, MergePartyRequest request, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Respond(await service.MergeAsync(id, actor, request, clock.UtcNow, ct)))
            .RequireAuthorization(CorePermissions.PartyMerge).WithName("MergeParty");

        endpoints.MapGet("/api/v1/core/party-duplicates", async (IPartyDuplicateService service, string? status, CancellationToken ct) =>
            Respond(await service.ListAsync(status, null, ct)))
            .WithTags("Core Parties").WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.PartyView).WithName("ListPartyDuplicates");

        endpoints.MapPost("/api/v1/core/party-duplicates/{id:guid}/dismiss", async (HttpContext http, IPartyDuplicateService service, IClock clock, Guid id, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Respond(await service.DismissAsync(id, actor, clock.UtcNow, ct)))
            .WithTags("Core Parties").WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.PartyMerge).WithName("DismissPartyDuplicate");

        endpoints.MapPost("/api/v1/core/merge-log/{id:guid}/undo", async (HttpContext http, IPartyMergeService service, IClock clock, Guid id, UndoMergeRequest request, CancellationToken ct) =>
            !TryGetActor(http.User, out var actor) ? Results.Forbid() : Respond(await service.UndoAsync(id, actor, request, clock.UtcNow, ct)))
            .WithTags("Core Parties").WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.PartyMerge).WithName("UndoPartyMerge");

        endpoints.MapGet("/api/v1/core/merge-log", async (IPartyMergeService service, CancellationToken ct) =>
            Respond(await service.ListLogAsync(ct)))
            .WithTags("Core Parties").WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.PartyMerge).WithName("ListMergeLog");

        return endpoints;
    }

    private static void AddWarningHeader(HttpContext http, IReadOnlyList<string>? warnings)
    {
        if (warnings is null) return;
        foreach (var w in warnings)
            http.Response.Headers.Append("Warning", $"299 core \"{w}\"");
    }

    private static IResult Detail(HttpContext http, Result<PartyDetail> result)
        => result.IsSuccess ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion) : FromError(result.Error);

    private static IResult Respond<T>(Result<T> result)
        => result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);

    private static IResult FromError(Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }

    // The JWT is read with MapInboundClaims = false, so a role arrives as "role"/"roles" rather than as
    // ClaimTypes.Role and ClaimsPrincipal.IsInRole alone would never match.
    private static bool IsOwnerExecutive(ClaimsPrincipal principal)
        => principal.Claims.Any(c =>
            (c.Type == ClaimTypes.Role || c.Type == "role" || c.Type == "roles") &&
            string.Equals(c.Value, OwnerExecutiveRole, StringComparison.Ordinal));

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
