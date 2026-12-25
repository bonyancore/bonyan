using System.Security.Claims;
using Construction.Closeout.Contracts;
using Construction.Closeout.Contracts.Dtos;
using Construction.Closeout.Core.Application;
using Construction.Kernel;
using Construction.Modules;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Closeout.Api;

public static class PunchItemEndpoints
{
    public static IEndpointRouteBuilder MapPunchItemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/closeout/punch-items")
            .WithTags("Closeout Punch Items")
            .WithMetadata(new ModuleCodeEndpointMetadata("closeout"));

        group.MapGet("", async (
            HttpContext context,
            IPunchItemService service,
            Guid projectId,
            string? status,
            string? phase,
            CancellationToken ct) =>
        {
            var result = await service.ListAsync(projectId, status, phase, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(CloseoutPermissions.View)
            .WithName("ListPunchItems")
            .Produces<IReadOnlyList<PunchItemDto>>()
            .WithSummary("List closeout punch items for a project");

        group.MapGet("/{id:guid}", async (HttpContext context, IPunchItemService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(CloseoutPermissions.View)
            .WithName("GetPunchItem")
            .Produces<PunchItemDto>()
            .WithSummary("Read one closeout punch item");

        group.MapPost("", async (HttpContext context, IPunchItemService service,
            RaisePunchItemRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.RaiseAsync(actorId, request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/closeout/punch-items/{result.Value.Id}", result.Value)
                : FromError(context, result.Error);
        }).RequireAuthorization(CloseoutPermissions.Manage)
            .WithName("RaisePunchItem")
            .Produces<PunchItemDto>(StatusCodes.Status201Created)
            .WithSummary("Raise a closeout punch item");

        group.MapPost("/{id:guid}/close", async (HttpContext context, IPunchItemService service,
            Guid id, ClosePunchItemRequest? request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.CloseAsync(actorId, id, request ?? new ClosePunchItemRequest(null), ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(CloseoutPermissions.Manage)
            .WithName("ClosePunchItem")
            .Produces<PunchItemDto>()
            .WithSummary("Close a closeout punch item");

        return endpoints;
    }

    private static bool TryActor(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse((principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub"))?.Value, out id)
        && id != Guid.Empty;

    private static IResult FromError(HttpContext context, Error error)
    {
        var message = error.Code.StartsWith("closeout.", StringComparison.Ordinal)
            ? (context.Request.Headers["Accept-Language"].ToString().Contains("ar", StringComparison.OrdinalIgnoreCase)
                ? CloseoutErrorCodes.Arabic(error.Code)
                : CloseoutErrorCodes.English(error.Code))
            : error.Message;
        var localized = error with { Message = message };
        var (status, problem) = localized.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
}
