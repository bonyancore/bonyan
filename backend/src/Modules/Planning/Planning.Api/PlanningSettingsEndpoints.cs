using System.Security.Claims;
using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Settings;
using Construction.Web.ETag;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class PlanningSettingsEndpoints
{
    public static IEndpointRouteBuilder MapPlanningSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning/projects/{projectId:guid}/settings")
            .WithTags("Planning Settings").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));

        group.MapGet("", async (HttpContext context, IPlanningSettingsService service, Guid projectId,
            CancellationToken ct) =>
        {
            var result = await service.GetAsync(projectId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ScheduleView).WithName("GetPlanningSettings");

        group.MapPut("", async (HttpContext context, IPlanningSettingsService service, IIfMatchAccessor ifMatch,
            Guid projectId, UpdatePlanningSettingsRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, false, out var version, out var error)) return error!;
            var result = await service.UpdateAsync(actor, projectId, version, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ScheduleManage).WithName("UpdatePlanningSettings");

        return app;
    }

    private static IResult Ok(HttpContext context, PlanningSettingsDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Ok(value);
    }

    private static IResult Error(Construction.Kernel.Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }

    private static bool TryActor(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse((principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub"))?.Value,
            out id) && id != Guid.Empty;
}
