using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api.Endpoints;

/// <summary>
/// Minimal API endpoints for tenant user listing and employee invitations (Spec 01 §7.2, BR-PLT-08, PLT-111).
/// Strictly uses the authenticated tenant claim (<c>tid</c>) for tenant ownership.
/// </summary>
public static class UserEndpoints
{
    public const string UserViewPermission = "platform.user.view";
    public const string UserManagePermission = "platform.user.manage";

    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/users")
            .WithTags("Platform Users")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        // GET /api/v1/platform/users
        group.MapGet("", async (
                HttpContext httpContext,
                [FromServices] IUserManagementService userService,
                string? status,
                string? roleCode,
                Guid? projectId,
                string? q,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var items = await userService.ListUsersAsync(tenantId, status, roleCode, projectId, q, ct);
                return Results.Ok(new { items });
            })
            .RequireAuthorization(UserViewPermission)
            .WithName("ListUsers")
            .WithSummary("List users in the authenticated tenant");

        // POST /api/v1/platform/users
        group.MapPost("", async (
                HttpContext httpContext,
                [FromServices] IUserManagementService userService,
                [FromBody] InviteUserRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await userService.InviteUserAsync(tenantId, actorId, request, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/users/{result.Value.Id}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UserManagePermission)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Optional))
            .WithName("InviteUser")
            .WithSummary("Invite an employee to the authenticated tenant with roles and optional project assignments");

        // POST /api/v1/platform/users/{id:guid}/resend-invitation
        group.MapPost("/{id:guid}/resend-invitation", async (
                HttpContext httpContext,
                [FromServices] IUserManagementService userService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await userService.ResendInvitationAsync(tenantId, actorId, id, ct);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UserManagePermission)
            .WithName("ResendUserInvitation")
            .WithSummary("Revoke stale invitation and re-send a fresh invitation link to an invited user");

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
