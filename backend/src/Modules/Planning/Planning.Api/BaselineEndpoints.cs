using System.Security.Claims;
using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Baselines;
using Construction.Web.ETag;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class BaselineEndpoints
{
    public static IEndpointRouteBuilder MapBaselineEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning")
            .WithTags("Planning Baselines")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));

        group.MapGet("/projects/{projectId:guid}/baselines", async (
                IBaselineService service, Guid projectId, CancellationToken ct) =>
            {
                var result = await service.ListAsync(projectId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ScheduleEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.BaselineView)
            .Produces<IReadOnlyList<BaselineDto>>()
            .WithName("ListBaselines")
            .WithSummary("List a project's baseline versions");

        group.MapPost("/projects/{projectId:guid}/baselines", async (
                HttpContext context, IBaselineService service, Guid projectId,
                CreateBaselineRequest request, CancellationToken ct) =>
            {
                var result = await service.CreateAsync(projectId, request, ct).ConfigureAwait(false);
                if (result.IsFailure)
                    return ScheduleEndpoints.FromError(result.Error);
                SetETag(context, result.Value);
                return Results.Created($"/api/v1/planning/baselines/{result.Value.Id}", result.Value);
            })
            .RequireAuthorization(PlanningPermissions.BaselineCreate)
            .WithMetadata(IdempotencyMetadata.Required)
            .Produces<BaselineDto>(StatusCodes.Status201Created)
            .WithName("CreateBaseline")
            .WithSummary("Create a draft baseline from the calculated schedule");

        group.MapGet("/baselines/{baselineId:guid}", async (
                HttpContext context, IBaselineService service, Guid baselineId, string? include, CancellationToken ct) =>
                Respond(context, await service.GetAsync(baselineId, include == "activities", ct).ConfigureAwait(false)))
            .RequireAuthorization(PlanningPermissions.BaselineView)
            .Produces<BaselineDto>()
            .WithName("GetBaseline")
            .WithSummary("Get a baseline, optionally with its activities");

        group.MapPost("/baselines/{baselineId:guid}/refresh", async (
                HttpContext context, IBaselineService service, IIfMatchAccessor ifMatch, Guid baselineId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                return Respond(context, await service.RefreshAsync(baselineId, version, ct).ConfigureAwait(false));
            })
            .RequireAuthorization(PlanningPermissions.BaselineCreate)
            .Produces<BaselineDto>()
            .WithName("RefreshBaseline")
            .WithSummary("Copy the working schedule into the draft again");

        group.MapPost("/baselines/{baselineId:guid}/approve", async (
                HttpContext context, IBaselineService service, IIfMatchAccessor ifMatch, Guid baselineId,
                ApproveBaselineRequest request, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                if (!Guid.TryParse(context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor))
                    return Results.Forbid();
                return Respond(context, await service.ApproveAsync(actor, baselineId, version, request, ct).ConfigureAwait(false));
            })
            .RequireAuthorization(PlanningPermissions.BaselineApprove)
            .Produces<BaselineDto>()
            .WithName("ApproveBaseline")
            .WithSummary("Freeze the baseline and publish its planned curve");

        group.MapPost("/baselines/{baselineId:guid}/cancel", async (
                HttpContext context, IBaselineService service, IIfMatchAccessor ifMatch, Guid baselineId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                return Respond(context, await service.CancelAsync(baselineId, version, ct).ConfigureAwait(false));
            })
            .RequireAuthorization(PlanningPermissions.BaselineCreate)
            .Produces<BaselineDto>()
            .WithName("CancelBaseline")
            .WithSummary("Cancel a draft baseline");

        group.MapGet("/projects/{projectId:guid}/planned-progress", async (
                IBaselineService service, Guid projectId, DateOnly asOf, Guid? workPackageId, CancellationToken ct) =>
            {
                var result = await service.GetPlannedProgressAsync(projectId, asOf, workPackageId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ScheduleEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.BaselineView)
            .Produces<PlannedProgressDto>()
            .WithName("GetPlannedProgress")
            .WithSummary("Planned percent at a date from the current baseline");

        return app;
    }

    private static IResult Respond(HttpContext context, Construction.Kernel.Result<BaselineDto> result)
    {
        if (result.IsFailure)
            return ScheduleEndpoints.FromError(result.Error);
        SetETag(context, result.Value);
        return Results.Ok(result.Value);
    }

    private static void SetETag(HttpContext context, BaselineDto baseline) =>
        context.Response.Headers.ETag = ETagHelper.ToETag(unchecked((uint)baseline.RowVersion));
}
