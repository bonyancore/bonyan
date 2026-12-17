using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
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

        // GET /api/v1/core/projects/{id}/members - project members (proxy to Platform, Spec 02 §7.2)
        group.MapGet("/{id:guid}/members", async (
                IProjectContext projectContext,
                IProjectMembersDirectory members,
                Guid id,
                bool? includeEnded,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext
                    .EnsureAccessAsync(id, isWrite: false, CorePermissions.ProjectView, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var rows = await members.ListAsync(id, includeEnded ?? false, cancellationToken)
                    .ConfigureAwait(false);
                return Results.Ok(rows);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("ListCoreProjectMembers")
            .WithSummary("List the project's members")
            .WithDescription("Reads the Platform membership rows for the project. Pass includeEnded=true to include ended memberships. Requires core.project.view.");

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

                // Contract value is visible to callers with core.cost_visibility.view (or project.manage),
                // or to site roles when project.site_roles_see_costs is enabled (BR-COR-38).
                var canSeeContractValue =
                    (await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.CostVisibilityView, cancellationToken).ConfigureAwait(false)).IsSuccess
                    || (await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.ProjectManage, cancellationToken).ConfigureAwait(false)).IsSuccess;

                var result = await service.GetDetailAsync(id, canSeeContractValue, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("GetProject")
            .WithSummary("Get project details")
            .WithDescription("Retrieves project details by ID. The contract value is omitted unless the caller has core.project.manage on the project. Requires core.project.view permission.");

        // GET /api/v1/core/projects - List Projects (keyset pagination)
        group.MapGet("", async (
                IProjectContext projectContext,
                IProjectService service,
                string? status,
                string? projectType,
                Guid? clientPartyId,
                string? q,
                string? cursor,
                int? limit,
                CancellationToken cancellationToken) =>
            {
                var visible = await projectContext.GetVisibleProjectsAsync(cancellationToken).ConfigureAwait(false);

                var result = await service.ListAsync(
                        new ProjectListQuery(
                            status, projectType, clientPartyId, q,
                            visible.HasViewAll ? null : visible.ProjectIds,
                            cursor, limit ?? 50),
                        cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("ListProjects")
            .WithSummary("List projects")
            .WithDescription("Lists the projects the caller can see, newest first, with keyset pagination (cursor, limit). Filters: status, projectType, clientPartyId, q. Requires core.project.view permission.");

        // PATCH /api/v1/core/projects/{id} - Edit Project
        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                UpdateProjectRequest request,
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

                var result = await service.UpdateAsync(id, actorId, request, expectedRowVersion, true, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("UpdateProject")
            .WithSummary("Edit project details")
            .WithDescription("Partial update: only the fields that are sent change. Closed and cancelled projects are read-only. Requires core.project.manage permission and If-Match header.");

        // POST /api/v1/core/projects/{id}/start-setup - draft -> setup
        group.MapPost("/{id:guid}/start-setup", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IProjectService service,
                IIfMatchAccessor ifMatch,
                Guid id,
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

                var result = await service.StartSetupAsync(id, actorId, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("StartProjectSetup")
            .WithSummary("Start setup of a draft project")
            .WithDescription("Moves a draft project (for example one created from a won tender) to setup. Needs a client and planned dates. Requires core.project.manage permission and If-Match header.");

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

                var mayOverride = request.Override
                    && (await projectContext
                        .EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectActivateOverride, cancellationToken)
                        .ConfigureAwait(false)).IsSuccess;

                var result = await service.ActivateAsync(id, actorId, request, expectedRowVersion, mayOverride, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithIfMatchRequired()
            .WithName("ActivateProject")
            .WithSummary("Activate a project")
            .WithDescription("Activates a project after a fresh readiness evaluation. Blockers refuse the activation unless override is sent with a reason of at least 10 characters by a caller holding core.project.activate_override. Requires core.project.manage permission and If-Match header.");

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

                if (request.Override)
                {
                    // BR-COR-17: closing over open items needs the same authority as overriding go-live.
                    var overrideAccess = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectActivateOverride, cancellationToken).ConfigureAwait(false);
                    if (overrideAccess.IsFailure)
                    {
                        return FromError(overrideAccess.Error);
                    }
                }

                var result = await service.CloseAsync(
                    id, actorId, request.ActualEndDate, request.Reason, expectedRowVersion, request.Override, cancellationToken)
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
