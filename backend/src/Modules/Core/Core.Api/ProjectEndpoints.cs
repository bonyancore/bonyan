using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class ProjectEndpoints
{
    public static IEndpointRouteBuilder MapProjectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/projects")
            .WithTags("Core Projects")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // POST /api/v1/core/projects - Create Project
        group.MapPost("", async (
                HttpContext httpContext,
                IProjectService service,
                CreateProjectRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/projects/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectCreate)
            .WithName("CreateProject")
            .WithSummary("Create a new project")
            .WithDescription("Creates a new project with generated PRJ code. Requires core.project.create permission.");

        // GET /api/v1/core/projects/{id} - Get Project
        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.ProjectView, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("GetProject")
            .WithSummary("Get project details")
            .WithDescription("Retrieves project details by ID. Requires core.project.view permission.");

        // POST /api/v1/core/projects/{id}/activate - Activate Project
        group.MapPost("/{id:guid}/activate", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                ActivateProjectRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ActivateAsync(id, actorId, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("ActivateProject")
            .WithSummary("Activate a project")
            .WithDescription("Activates a project and sets actual start date. Requires core.project.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/projects/{id}/hold - Hold Project
        group.MapPost("/{id:guid}/hold", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                ProjectStateActionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.HoldAsync(
                    id, actorId, request.Reason ?? string.Empty, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("HoldProject")
            .WithSummary("Put project on hold")
            .WithDescription("Puts a project on hold. Requires core.project.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/projects/{id}/resume - Resume Project
        group.MapPost("/{id:guid}/resume", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ResumeAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("ResumeProject")
            .WithSummary("Resume a project from hold")
            .WithDescription("Resumes a project from hold status. Requires core.project.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/projects/{id}/begin-closing - Begin Closing Project
        group.MapPost("/{id:guid}/begin-closing", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectClose, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.BeginClosingAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectClose)
            .WithIfMatchRequired()
            .WithName("BeginClosingProject")
            .WithSummary("Begin project closing process")
            .WithDescription("Initiates project closing process. Requires core.project.close permission and If-Match header for concurrency.");

        // POST /api/v1/core/projects/{id}/close - Close Project
        group.MapPost("/{id:guid}/close", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CloseProjectRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectClose, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.CloseAsync(
                    id, actorId, request.ActualEndDate, request.Reason, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectClose)
            .WithIfMatchRequired()
            .WithName("CloseProject")
            .WithSummary("Close a project")
            .WithDescription("Closes a project. Requires core.project.close permission and If-Match header for concurrency.");

        // POST /api/v1/core/projects/{id}/reopen - Reopen Project
        group.MapPost("/{id:guid}/reopen", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                ProjectStateActionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectReopen, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ReopenAsync(
                    id, actorId, request.Reason ?? string.Empty, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectReopen)
            .WithIfMatchRequired()
            .WithName("ReopenProject")
            .WithSummary("Reopen a closed project")
            .WithDescription("Reopens a closed project. Requires core.project.reopen permission and If-Match header for concurrency.");

        // POST /api/v1/core/projects/{id}/cancel - Cancel Project
        group.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.CancelAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("CancelProject")
            .WithSummary("Cancel a project")
            .WithDescription("Cancels a project. Requires core.project.manage permission and If-Match header for concurrency.");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
