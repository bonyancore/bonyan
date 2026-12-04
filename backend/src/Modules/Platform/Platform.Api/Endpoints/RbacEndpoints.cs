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
/// Minimal API endpoints for RBAC Roles, Permissions, Limits, and User Role Assignments (Spec 01 §7.3, PLT-107).
/// </summary>
public static class RbacEndpoints
{
    public const string RoleViewPermission = "platform.role.view";
    public const string RoleManagePermission = "platform.role.manage";
    public const string UserViewPermission = "platform.user.view";
    public const string UserManagePermission = "platform.user.manage";

    public static IEndpointRouteBuilder MapRbacEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var platformGroup = endpoints.MapGroup("/api/v1/platform")
            .WithTags("Platform RBAC")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        // 0. GET /api/v1/platform/permissions (Spec 01 §7.3:5965)
        platformGroup.MapGet("/permissions", async (
                [FromServices] IRoleService roleService,
                string? module,
                CancellationToken ct) =>
            {
                var items = await roleService.GetPermissionsCatalogueAsync(module, ct);
                return Results.Ok(new { items });
            })
            .RequireAuthorization(RoleViewPermission)
            .WithName("ListPermissionsCatalogue")
            .WithSummary("List active official platform permissions");

        // 1. GET /api/v1/platform/roles
        platformGroup.MapGet("/roles", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                string? kind,
                string? audience,
                bool? isAssignable,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var items = await roleService.ListRolesAsync(tenantId, kind, audience, isAssignable, ct);
                return Results.Ok(new { items });
            })
            .RequireAuthorization(RoleViewPermission)
            .WithName("ListRoles")
            .WithSummary("List tenant roles");

        // 2. POST /api/v1/platform/roles
        platformGroup.MapPost("/roles", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                [FromBody] CreateRoleRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await roleService.CreateRoleAsync(tenantId, actorId, request, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/roles/{result.Value.Id}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleManagePermission)
            .WithName("CreateRole")
            .WithSummary("Create a custom tenant role");

        // 3. GET /api/v1/platform/roles/{id}
        platformGroup.MapGet("/roles/{id:guid}", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var result = await roleService.GetRoleByIdAsync(tenantId, id, ct);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleViewPermission)
            .WithName("GetRoleById")
            .WithSummary("Get role metadata, permissions, and limits");

        // 4. PATCH /api/v1/platform/roles/{id} (Spec 01 §7.3:5983)
        platformGroup.MapPatch("/roles/{id:guid}", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                [FromBody] UpdateRoleRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await roleService.UpdateRoleAsync(tenantId, actorId, id, request, ct);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleManagePermission)
            .WithName("UpdateRole")
            .WithSummary("Update custom role metadata");

        // 5. DELETE /api/v1/platform/roles/{id}
        platformGroup.MapDelete("/roles/{id:guid}", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await roleService.DeleteRoleAsync(tenantId, actorId, id, ct);
                return result.IsSuccess
                    ? Results.NoContent()
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleManagePermission)
            .WithName("DeleteRole")
            .WithSummary("Delete an unused custom role");

        // 6. GET /api/v1/platform/roles/{id}/permissions
        platformGroup.MapGet("/roles/{id:guid}/permissions", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var result = await roleService.GetRolePermissionsAsync(tenantId, id, ct);
                return result.IsSuccess
                    ? Results.Ok(new { items = result.Value })
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleViewPermission)
            .WithName("GetRolePermissions")
            .WithSummary("List permission grants for a role");

        // 7. PUT /api/v1/platform/roles/{id}/permissions
        platformGroup.MapPut("/roles/{id:guid}/permissions", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                [FromBody] SetRolePermissionsRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await roleService.SetRolePermissionsAsync(tenantId, actorId, id, request, ct);
                return result.IsSuccess
                    ? Results.Ok(new { items = result.Value })
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleManagePermission)
            .WithName("SetRolePermissions")
            .WithSummary("Replace permission grants on a custom role");

        // 8. GET /api/v1/platform/roles/{id}/limits
        platformGroup.MapGet("/roles/{id:guid}/limits", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var result = await roleService.GetRoleLimitsAsync(tenantId, id, ct);
                return result.IsSuccess
                    ? Results.Ok(new { items = result.Value })
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleViewPermission)
            .WithName("GetRoleLimits")
            .WithSummary("List financial approval limits for a role");

        // 9. PUT /api/v1/platform/roles/{id}/limits
        platformGroup.MapPut("/roles/{id:guid}/limits", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                [FromBody] SetRoleLimitsRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await roleService.SetRoleLimitsAsync(tenantId, actorId, id, request, ct);
                return result.IsSuccess
                    ? Results.Ok(new { items = result.Value })
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(RoleManagePermission)
            .WithName("SetRoleLimits")
            .WithSummary("Replace financial approval limits on a custom role");

        // 10. GET /api/v1/platform/users/{id}/roles
        platformGroup.MapGet("/users/{id:guid}/roles", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                var result = await roleService.GetUserRolesAsync(tenantId, id, ct);
                return result.IsSuccess
                    ? Results.Ok(new { items = result.Value })
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UserViewPermission)
            .WithName("GetUserRoles")
            .WithSummary("List role assignments for a user");

        // 11. PUT /api/v1/platform/users/{id}/roles
        platformGroup.MapPut("/users/{id:guid}/roles", async (
                HttpContext httpContext,
                [FromServices] IRoleService roleService,
                Guid id,
                [FromBody] AssignUserRolesRequest request,
                CancellationToken ct) =>
            {
                if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await roleService.AssignUserRolesAsync(tenantId, actorId, id, request, ct);
                return result.IsSuccess
                    ? Results.Ok(new { items = result.Value })
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(UserManagePermission)
            .WithName("AssignUserRoles")
            .WithSummary("Replace role assignments for a user");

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