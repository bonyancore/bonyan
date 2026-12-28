using System.Security.Claims;
using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.SiteRequests;
using Construction.Web.ETag;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class SiteRequestEndpoints
{
    public static IEndpointRouteBuilder MapSiteRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning/site-requests")
            .WithTags("Planning Site Requests").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));
        group.MapPost("", async (HttpContext context, ISiteRequestService service, CreateSiteRequestInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.CreateAsync(actor, input, ct).ConfigureAwait(false);
            return result.IsSuccess ? Created(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestCreate)
            .WithMetadata(IdempotencyMetadata.Required).WithName("CreateSiteRequest");
        group.MapGet("/{id:guid}", async (HttpContext context, ISiteRequestService service, Guid id, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.GetAsync(actor, id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestView).WithName("GetSiteRequest");
        group.MapGet("", async (HttpContext context, ISiteRequestService service, Guid projectId, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.ListAsync(actor, projectId, false, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestView).WithName("ListSiteRequests");
        group.MapGet("/queue", async (HttpContext context, ISiteRequestService service, Guid projectId, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.ListAsync(actor, projectId, true, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestConfirm).WithName("SiteRequestQueue");
        group.MapPost("/{id:guid}/submit", async (HttpContext context, ISiteRequestService service,
            IIfMatchAccessor ifMatch, Guid id, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.SubmitAsync(actor, id, version, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestCreate).WithIfMatchRequired().WithName("SubmitSiteRequest");
        group.MapPost("/{id:guid}/confirm", async (HttpContext context, ISiteRequestService service,
            IIfMatchAccessor ifMatch, Guid id, ConfirmSiteRequestInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.ConfirmAsync(actor, id, version, input, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestConfirm).WithIfMatchRequired().WithName("ConfirmSiteRequest");
        MapDecision(group, "reject", PlanningPermissions.SiteRequestConfirm);
        MapDecision(group, "return", PlanningPermissions.SiteRequestConfirm);
        MapDecision(group, "cancel", PlanningPermissions.SiteRequestCreate);
        group.MapPost("/{id:guid}/complete", async (HttpContext context, ISiteRequestService service,
            IIfMatchAccessor ifMatch, Guid id, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.CompleteAsync(actor, id, version, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.SiteRequestConfirm)
            .WithIfMatchRequired()
            .WithName("CompleteSiteRequest")
            .WithSummary("Mark a site request as completed");
        return app;
    }

    private static void MapDecision(RouteGroupBuilder group, string action, string permission)
    {
        group.MapPost($"/{{id:guid}}/{action}", async (HttpContext context, ISiteRequestService service,
            IIfMatchAccessor ifMatch, Guid id, SiteRequestDecisionInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.DecideAsync(actor, id, version, action, input.Reason, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(permission).WithIfMatchRequired().WithName($"SiteRequest{char.ToUpperInvariant(action[0])}{action[1..]}");
    }
    private static IResult Created(HttpContext context, SiteRequestDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Created($"/api/v1/planning/site-requests/{value.Id}", value);
    }
    private static IResult Ok(HttpContext context, SiteRequestDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Ok(value);
    }
    private static IResult Error(Construction.Kernel.Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
    private static bool TryActor(ClaimsPrincipal user, out Guid id) =>
        Guid.TryParse((user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub"))?.Value, out id) && id != Guid.Empty;
}
