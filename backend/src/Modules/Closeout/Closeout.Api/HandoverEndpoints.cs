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

public static class HandoverEndpoints
{
    public static IEndpointRouteBuilder MapHandoverEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/closeout/handover-packages")
            .WithTags("Closeout Handover Packages")
            .WithMetadata(new ModuleCodeEndpointMetadata("closeout"));

        group.MapPost("/complete", async (HttpContext context, IHandoverPackageService service,
            CompleteHandoverRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.CompleteAsync(actorId, request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : FromError(context, result.Error);
        }).RequireAuthorization(CloseoutPermissions.Manage)
            .WithName("CompleteHandoverPackage")
            .Produces<HandoverPackageDto>()
            .WithSummary("Complete a closeout handover package");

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