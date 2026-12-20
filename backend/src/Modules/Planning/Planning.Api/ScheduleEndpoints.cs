using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Schedules;
using Construction.Web.ETag;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class ScheduleEndpoints
{
    public static IEndpointRouteBuilder MapPlanningEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning")
            .WithTags("Planning Schedules")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));

        group.MapGet("/projects/{projectId:guid}/schedule", async (
                HttpContext context, IScheduleService service, Guid projectId, CancellationToken ct) =>
            {
                var result = await service.GetForProjectAsync(projectId, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleView)
            .WithName("GetProjectSchedule")
            .WithSummary("Get a project's working schedule and activities");

        group.MapPost("/projects/{projectId:guid}/schedule", async (
                HttpContext context, IScheduleService service, Guid projectId,
                CreateScheduleRequest request, CancellationToken ct) =>
            {
                var result = await service.CreateAsync(projectId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CreatedWithETag(context,
                        $"/api/v1/planning/schedules/{result.Value.Id}", result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleManage)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateProjectSchedule")
            .WithSummary("Create the project's working schedule");

        group.MapGet("/schedules/{scheduleId:guid}", async (
                HttpContext context, IScheduleService service, Guid scheduleId, CancellationToken ct) =>
            {
                var result = await service.GetAsync(scheduleId, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleView)
            .WithName("GetSchedule")
            .WithSummary("Get a schedule with its activities and dependencies");

        group.MapPatch("/schedules/{scheduleId:guid}", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch,
                Guid scheduleId, UpdateScheduleRequest request, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.UpdateAsync(scheduleId, version, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleManage)
            .WithName("UpdateSchedule")
            .WithSummary("Update schedule details and status date");

        group.MapPost("/schedules/{scheduleId:guid}/freeze", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch,
                Guid scheduleId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.FreezeAsync(scheduleId, version, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleManage)
            .Produces<ScheduleDto>()
            .WithName("FreezeSchedule")
            .WithSummary("Freeze the schedule so activities and dates cannot change");

        group.MapPost("/schedules/{scheduleId:guid}/unfreeze", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch,
                Guid scheduleId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.UnfreezeAsync(scheduleId, version, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleManage)
            .Produces<ScheduleDto>()
            .WithName("UnfreezeSchedule")
            .WithSummary("Reopen a frozen schedule for editing");

        group.MapPost("/schedules/{scheduleId:guid}/calculate", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch,
                Guid scheduleId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.CalculateAsync(scheduleId, version, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ScheduleManage)
            .Produces<ScheduleDto>()
            .WithName("CalculateSchedule")
            .WithSummary("Calculate early and late dates over the project's working calendar");

        group.MapPost("/schedules/{scheduleId:guid}/import", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch,
                Guid scheduleId, ImportScheduleRequest request, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.ImportAsync(scheduleId, version, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ActivityManage)
            .Produces<ScheduleDto>()
            .WithName("ImportSchedule")
            .WithSummary("Import activities into the schedule from CSV");

        group.MapPost("/schedules/{scheduleId:guid}/activities", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch, Guid scheduleId,
                CreateActivityRequest request, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.CreateActivityAsync(scheduleId, version, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CreatedWithETag(context,
                        $"/api/v1/planning/activities/{result.Value.Id}", result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ActivityManage)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateScheduleActivity")
            .WithSummary("Add a task, milestone, or summary activity");

        group.MapPatch("/activities/{activityId:guid}", async (
                HttpContext context, IScheduleService service, IIfMatchAccessor ifMatch,
                Guid activityId, UpdateActivityRequest request, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.UpdateActivityAsync(activityId, version, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? OkWithETag(context, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ActivityManage)
            .WithName("UpdateScheduleActivity")
            .WithSummary("Edit activity details");

        group.MapDelete("/activities/{activityId:guid}", async (
                IScheduleService service, IIfMatchAccessor ifMatch, Guid activityId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.DeleteActivityAsync(activityId, version, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ActivityManage)
            .WithName("DeleteScheduleActivity")
            .WithSummary("Remove an activity that has no children or dependencies");

        group.MapPost("/activities/{successorActivityId:guid}/dependencies", async (
                IScheduleService service, IIfMatchAccessor ifMatch,
                Guid successorActivityId, CreateDependencyRequest request, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.AddDependencyAsync(successorActivityId, version, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/planning/dependencies/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ActivityManage)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateActivityDependency")
            .WithSummary("Connect two activities with a dependency");

        group.MapDelete("/schedules/{scheduleId:guid}/dependencies/{dependencyId:guid}", async (
                IScheduleService service, IIfMatchAccessor ifMatch, Guid scheduleId,
                Guid dependencyId, CancellationToken ct) =>
            {
                if (!PlanningApiIfMatch.TryRead(ifMatch, required: true, out var version, out var error))
                    return error!;
                var result = await service.RemoveDependencyAsync(scheduleId, dependencyId, version, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
            })
            .RequireAuthorization(PlanningPermissions.ActivityManage)
            .WithName("DeleteActivityDependency")
            .WithSummary("Remove an activity dependency");

        return app;
    }

    private static IResult OkWithETag<T>(HttpContext context, T value, int rowVersion)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(unchecked((uint)rowVersion));
        return Results.Ok(value);
    }

    private static IResult CreatedWithETag<T>(HttpContext context, string uri, T value, int rowVersion)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(unchecked((uint)rowVersion));
        return Results.Created(uri, value);
    }

    internal static IResult FromError(Construction.Kernel.Error error)
    {
        var status = error.Type switch
        {
            Construction.Kernel.ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
            Construction.Kernel.ErrorType.NotFound => StatusCodes.Status404NotFound,
            Construction.Kernel.ErrorType.Conflict => StatusCodes.Status409Conflict,
            Construction.Kernel.ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            Construction.Kernel.ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            Construction.Kernel.ErrorType.PreconditionFailed => StatusCodes.Status412PreconditionFailed,
            Construction.Kernel.ErrorType.PreconditionRequired => StatusCodes.Status428PreconditionRequired,
            _ => StatusCodes.Status500InternalServerError
        };
        var message = PlanningErrorCodes.Messages.TryGetValue(error.Code, out var localized)
            ? localized.En
            : error.Message;
        var problem = new ProblemDetails { Status = status, Title = error.Code, Detail = message };
        problem.Extensions["code"] = error.Code;
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
}

internal static class PlanningApiIfMatch
{
    public static bool TryRead(
        IIfMatchAccessor accessor,
        bool required,
        out uint? rowVersion,
        out IResult? error)
    {
        rowVersion = null;
        error = null;
        var condition = accessor.Condition;
        if (condition.IsMissing)
        {
            if (!required)
                return true;
            error = Problem(StatusCodes.Status428PreconditionRequired, "platform.precondition_required");
            return false;
        }
        if (condition.IsMalformed)
        {
            error = Problem(StatusCodes.Status400BadRequest, "platform.precondition_failed");
            return false;
        }
        if (condition.IsWildcard)
            return true;
        foreach (var tag in condition.EntityTags)
        {
            if (ETagHelper.TryParseETag(tag, out var parsed))
            {
                rowVersion = parsed;
                return true;
            }
        }
        error = Problem(StatusCodes.Status412PreconditionFailed, "concurrency.precondition_failed");
        return false;
    }

    private static IResult Problem(int statusCode, string code) => Results.Json(
        new ProblemDetails { Status = statusCode, Title = code },
        statusCode: statusCode,
        contentType: "application/problem+json");
}
