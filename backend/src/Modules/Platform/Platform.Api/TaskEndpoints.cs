using System.Globalization;
using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Tasks;
using Construction.Platform.Core.Application.Tasks;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Api;

/// <summary>PLT-220 Platform Tasks endpoints (spec base route <c>/api/v1/platform/tasks</c>).</summary>
public static class TaskEndpoints
{
    public const string ViewAllPermission = "platform.task.view_all";
    public const string CreatePermission = "platform.task.create";
    public const string ManagePermission = "platform.task.manage";
    public const string CommentCreatePermission = "platform.comment.create";

    public static IEndpointRouteBuilder MapTaskEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/tasks")
            .WithTags("Platform Tasks")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("", async (
                HttpContext httpContext,
                ITaskQuery query,
                ITenantSetter tenantSetter,
                string? status,
                string? kind,
                Guid? projectId,
                DateOnly? dueBefore,
                Guid? assigneeId,
                string? module,
                bool? completedToday,
                string? search,
                string? cursor,
                int? limit,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var pageLimit = limit ?? 50;
                if (pageLimit is < 1 or > 100)
                {
                    return PlatformApiResults.FromError(Error.Validation(
                        PlatformErrorCodes.InvalidPagination, "limit must be between 1 and 100."));
                }

                if (status is not null && !TaskTransitions.Statuses.Contains(status))
                {
                    return PlatformApiResults.FromError(TaskRules.InvalidStatus());
                }

                if (kind is not null && !TaskTransitions.Kinds.Contains(kind))
                {
                    return PlatformApiResults.FromError(TaskRules.InvalidKind());
                }

                if (!string.IsNullOrWhiteSpace(module) && module is not ("procurement" or "site" or "money" or "quality"))
                {
                    return PlatformApiResults.FromError(Error.Validation(
                        PlatformErrorCodes.TaskInvalidFilter, "module must be procurement, site, money or quality."));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var response = await query.ListAsync(
                    actorId,
                    new TaskListFilter(
                        status,
                        kind,
                        projectId,
                        dueBefore,
                        assigneeId,
                        module,
                        completedToday ?? false,
                        search,
                        cursor,
                        pageLimit),
                    cancellationToken);
                return Results.Ok(response);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Disabled)
            .WithName("ListTasks")
            .Produces<TaskListResponse>()
            .WithSummary("List the current user's Platform tasks with board counts")
            .WithDescription(
                "Tenant-scoped and keyset-paginated. Own tasks by default; other users' tasks require platform.task.view_all. Counts cover the full matching dataset.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                ITaskQuery query,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var task = await query.GetAsync(actorId, id, cancellationToken);
                return task is null
                    ? PlatformApiResults.FromError(Error.NotFound(
                        PlatformErrorCodes.TaskNotFound, PlatformErrorCodes.English(PlatformErrorCodes.TaskNotFound)))
                    : Results.Ok(task);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Disabled)
            .WithName("GetTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Read one Platform task")
            .WithDescription("Requires task visibility (assignee, or platform.task.view_all within visible projects).");

        group.MapPost("", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                CreateTaskRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.CreateAsync(actorId, request, cancellationToken);
                if (result.IsFailure)
                {
                    return PlatformApiResults.FromError(result.Error);
                }

                SetEtag(httpContext, result.Value.RowVersion);
                return Results.Created($"/api/v1/platform/tasks/{result.Value.Id}", result.Value);
            })
            .RequireAuthorization(CreatePermission)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateTask")
            .Produces<TaskSummaryDto>(StatusCodes.Status201Created)
            .WithSummary("Create a manual Platform task")
            .WithDescription("Requires platform.task.create. Validates assignee project membership and caller project access.");

        group.MapPost("/{id:guid}/start", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetIfMatch(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.StartAsync(id, version, actorId, cancellationToken);
                return ToActionResult(httpContext, result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("StartTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Start a task (requires If-Match)")
            .WithDescription("Moves open to in_progress. Allowed for the assignee or a user with platform.task.manage.");

        group.MapPost("/{id:guid}/complete", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                CompleteTaskRequest? request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetIfMatch(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.CompleteAsync(id, request?.Note, version, actorId, cancellationToken);
                return ToActionResult(httpContext, result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CompleteTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Complete a task (requires If-Match)")
            .WithDescription("Moves open, in_progress or snoozed to the final done status and records completion.");

        group.MapPost("/{id:guid}/snooze", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                SnoozeTaskRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetIfMatch(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.SnoozeAsync(id, request.SnoozedUntil, request.Reason, version, actorId, cancellationToken);
                return ToActionResult(httpContext, result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("SnoozeTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Snooze a task until a follow-up time (requires If-Match)")
            .WithDescription("Moves open or in_progress to snoozed with a required future snoozedUntil time.");

        group.MapPost("/{id:guid}/resume", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetIfMatch(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.ResumeAsync(id, version, actorId, cancellationToken);
                return ToActionResult(httpContext, result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("ResumeTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Resume a snoozed task (requires If-Match)")
            .WithDescription("Moves snoozed to open before its follow-up time. Allowed for the assignee or a user with platform.task.manage.");

        group.MapPost("/{id:guid}/reassign", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                ReassignTaskRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetIfMatch(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.ReassignAsync(id, request.AssigneeId, version, actorId, cancellationToken);
                return ToActionResult(httpContext, result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("ReassignTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Reassign a task (requires If-Match)")
            .WithDescription("Allowed for the assignee or a user with platform.task.manage. Validates the new assignee's project membership.");

        group.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                CancelTaskRequest? request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetIfMatch(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.CancelAsync(id, request?.Reason, version, actorId, cancellationToken);
                return ToActionResult(httpContext, result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CancelTask")
            .Produces<TaskSummaryDto>()
            .WithSummary("Cancel a task (requires If-Match)")
            .WithDescription("Moves open, in_progress or snoozed to the final cancelled status. Cancelled tasks never return to the active board.");

        group.MapGet("/{id:guid}/comments", async (
                HttpContext httpContext,
                ITaskQuery query,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await query.ListCommentsAsync(actorId, id, cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Disabled)
            .WithName("ListTaskComments")
            .Produces<TaskCommentListResponse>()
            .WithSummary("List comments on a Platform task")
            .WithDescription("Uses entityType=platform.task. External users only receive shared_external comments.");

        group.MapPost("/{id:guid}/comments", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                CreateTaskCommentRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.CreateCommentAsync(id, request, actorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/tasks/{id}/comments", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(CommentCreatePermission)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateTaskComment")
            .Produces<TaskCommentDto>(StatusCodes.Status201Created)
            .WithSummary("Add a comment to a Platform task")
            .WithDescription("Requires platform.comment.create. Adds author, assignee and mentioned users as watchers and notifies watchers.");

        group.MapPatch("/{id:guid}/comments/{commentId:guid}", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                Guid commentId,
                UpdateTaskCommentRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.EditCommentAsync(id, commentId, request, actorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(CommentCreatePermission)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("UpdateTaskComment")
            .Produces<TaskCommentDto>()
            .WithSummary("Edit a Platform task comment")
            .WithDescription("The author may edit within 15 minutes. A user with platform.comment.moderate may edit at any time.");

        group.MapDelete("/{id:guid}/comments/{commentId:guid}", async (
                HttpContext httpContext,
                ITaskService tasks,
                ITenantSetter tenantSetter,
                Guid id,
                Guid commentId,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await tasks.DeleteCommentAsync(id, commentId, actorId, cancellationToken);
                return result.IsSuccess
                    ? Results.NoContent()
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(CommentCreatePermission)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("DeleteTaskComment")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Soft-delete a Platform task comment")
            .WithDescription("The author or a user with platform.comment.moderate may soft-delete a comment.");

        return endpoints;
    }

    private static IResult ToActionResult(HttpContext httpContext, Result<TaskSummaryDto> result)
    {
        if (result.IsFailure)
        {
            return PlatformApiResults.FromError(result.Error);
        }

        SetEtag(httpContext, result.Value.RowVersion);
        return Results.Ok(result.Value);
    }

    private static void SetEtag(HttpContext httpContext, int rowVersion) =>
        httpContext.Response.Headers["ETag"] = $"\"{rowVersion.ToString(CultureInfo.InvariantCulture)}\"";

    private static bool TryGetIfMatch(HttpContext httpContext, out int version, out IResult? failure)
    {
        version = 0;
        failure = null;
        var raw = httpContext.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            failure = PlatformApiResults.FromError(Error.PreconditionRequired(
                PlatformErrorCodes.PreconditionRequired,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionRequired)));
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            trimmed = trimmed[1..^1];
        }

        if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out version) || version <= 0)
        {
            failure = PlatformApiResults.FromError(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                "The If-Match header must carry the task row version."));
            return false;
        }

        return true;
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        tenantId = Guid.Empty;
        actorId = Guid.Empty;
        var tenant = principal.FindFirst("tid");
        var actor = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(tenant?.Value, out tenantId) && tenantId != Guid.Empty
            && Guid.TryParse(actor?.Value, out actorId) && actorId != Guid.Empty;
    }
}
