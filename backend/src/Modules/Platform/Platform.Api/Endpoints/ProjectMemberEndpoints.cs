using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api.Endpoints;

/// <summary>
/// Minimal API endpoints for Project Membership and caller effective permissions
/// (Spec 01 §7.3, PLT-108, BR-PLT-10/11/12/13).
/// </summary>
public static class ProjectMemberEndpoints
{
    public const string ProjectMemberManagePermission = "platform.project_member.manage";

    public static IEndpointRouteBuilder MapProjectMemberEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var platformGroup = endpoints.MapGroup("/api/v1/platform")
            .WithTags("Platform Project Membership")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));
            .WithTags("Platform Project Membership");

        // 1. GET /api/v1/platform/projects/{projectId}/members (Spec 01 §7.3)
        platformGroup.MapGet("/projects/{projectId:guid}/members", async (
                HttpContext httpContext,
                [FromServices] IProjectContext projectContext,
                [FromServices] IProjectMembershipService membershipService,
                Guid projectId,
                bool? includeEnded,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(projectId, isWrite: false, ProjectMemberManagePermission, ct);
                if (access.IsFailure)
                {
                    return PlatformApiResults.FromError(access.Error);
                }

                var items = await membershipService.ListMembersAsync(
                    tenantId,
                    projectId,
                    includeEnded ?? false,
                    ct);
                return Results.Ok(new { items });
            })
            .RequireAuthorization(ProjectMemberManagePermission)
            .WithName("ListProjectMembers")
            .WithSummary("List members assigned to a project");

        // 2. POST /api/v1/platform/projects/{projectId}/members (Spec 01 §7.3)
        platformGroup.MapPost("/projects/{projectId:guid}/members", async (
                HttpContext httpContext,
                [FromServices] IProjectContext projectContext,
                [FromServices] IProjectMembershipService membershipService,
                Guid projectId,
                [FromBody] AddProjectMemberRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(projectId, isWrite: true, ProjectMemberManagePermission, ct);
                if (access.IsFailure)
                {
                    return PlatformApiResults.FromError(access.Error);
                }

                var result = await membershipService.AddMemberAsync(tenantId, projectId, actorId, request, ct);
                return result.IsSuccess
                    ? Results.Created(
                        $"/api/v1/platform/projects/{projectId}/members/{result.Value.UserId}",
                        result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(ProjectMemberManagePermission)
            .WithName("AddProjectMember")
            .WithSummary("Add a user to a project");

        // 3. PATCH /api/v1/platform/projects/{projectId}/members/{userId} (Spec 01 §7.3)
        platformGroup.MapPatch("/projects/{projectId:guid}/members/{userId:guid}", async (
                HttpContext httpContext,
                [FromServices] IProjectContext projectContext,
                [FromServices] IProjectMembershipService membershipService,
                Guid projectId,
                Guid userId,
                [FromBody] UpdateProjectMemberRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(projectId, isWrite: true, ProjectMemberManagePermission, ct);
                if (access.IsFailure)
                {
                    return PlatformApiResults.FromError(access.Error);
                }

                var result = await membershipService.UpdateMemberAsync(
                    tenantId, projectId, userId, actorId, request, ct);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(ProjectMemberManagePermission)
            .WithName("UpdateProjectMember")
            .WithSummary("Update or reactivate a project membership");

        // 4. DELETE /api/v1/platform/projects/{projectId}/members/{userId} (Spec 01 §7.3)
        platformGroup.MapDelete("/projects/{projectId:guid}/members/{userId:guid}", async (
                HttpContext httpContext,
                [FromServices] IProjectContext projectContext,
                [FromServices] IProjectMembershipService membershipService,
                Guid projectId,
                Guid userId,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(projectId, isWrite: true, ProjectMemberManagePermission, ct);
                if (access.IsFailure)
                {
                    return PlatformApiResults.FromError(access.Error);
                }

                var result = await membershipService.EndMemberAsync(tenantId, projectId, userId, actorId, ct);
                return result.IsSuccess
                    ? Results.NoContent()
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(ProjectMemberManagePermission)
            .WithName("EndProjectMember")
            .WithSummary("End a user's project membership immediately");

        // 5. GET /api/v1/platform/me/permissions?projectId=... (Spec 01 §7.3)
        platformGroup.MapGet("/me/permissions", async (
                HttpContext httpContext,
                [FromServices] IAuthorizationContext authorizationContext,
                [FromServices] IProjectContext projectContext,
                Guid? projectId,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var userId))
                {
                    return Results.Unauthorized();
                }

                ProjectMemberEffectiveScope? projectScope = null;
                if (projectId.HasValue)
                {
                    var access = await projectContext.EnsureAccessAsync(projectId.Value, isWrite: false, requiredPermissionCode: null, ct);
                    if (access.IsFailure)
                    {
                        return PlatformApiResults.FromError(access.Error);
                    }

                    projectScope = await projectContext.GetMemberScopeAsync(projectId.Value, ct);
                }

                var snapshot = await authorizationContext.GetEffectiveAuthorizationAsync(
                    tenantId,
                    userId,
                    projectId,
                    ct);

                var visible = await projectContext.GetVisibleProjectsAsync(ct);

                var response = new MePermissionsResponse(
                    UserId: userId,
                    TenantId: tenantId,
                    ProjectId: projectId,
                    Roles: snapshot.RoleCodes.OrderBy(r => r, StringComparer.Ordinal).ToArray(),
                    Permissions: snapshot.Permissions.Keys.OrderBy(p => p, StringComparer.Ordinal).ToArray(),
                    HasProjectViewAll: visible.HasViewAll,
                    VisibleProjectIds: visible.ProjectIds.OrderBy(id => id).ToArray(),
                    ProjectScope: projectScope);

                return Results.Ok(response);
            })
            .RequireAuthorization()
            .WithName("GetMyPermissions")
            .WithSummary("Get effective permissions and visible projects for the authenticated user");

        return endpoints;
    }

    private static bool TryGetTenantAndActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        tenantId = Guid.Empty;
        actorId = Guid.Empty;
        var tenantClaim = principal.FindFirstValue("tid");
        var actorClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(tenantClaim, out tenantId)
            && tenantId != Guid.Empty
            && Guid.TryParse(actorClaim, out actorId)
            && actorId != Guid.Empty;
    }
}
