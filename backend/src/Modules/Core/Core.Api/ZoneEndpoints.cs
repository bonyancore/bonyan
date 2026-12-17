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

public static class ZoneEndpoints
{
    public static IEndpointRouteBuilder MapZoneEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var projectGroup = endpoints.MapGroup("/api/v1/core/projects/{id:guid}/zones")
            .WithTags("Core Zones")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // GET /api/v1/core/projects/{id}/zones - List project zone hierarchy
        projectGroup.MapGet("", async (
                IProjectContext projectContext,
                IZoneService service,
                Guid id,
                string? zoneType,
                Guid? parentId,
                string? status,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.ZoneView, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.GetTreeAsync(id, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                IEnumerable<ZoneSummary> items = result.Value;
                if (!string.IsNullOrWhiteSpace(zoneType))
                {
                    items = items.Where(z => string.Equals(z.ZoneType, zoneType.Trim(), StringComparison.OrdinalIgnoreCase));
                }
                if (parentId is { } pid)
                {
                    items = items.Where(z => z.ParentId == pid);
                }
                if (!string.IsNullOrWhiteSpace(status))
                {
                    items = items.Where(z => string.Equals(z.Status, status.Trim(), StringComparison.OrdinalIgnoreCase));
                }

                return Results.Ok(items.ToList());
            })
            .RequireAuthorization(CorePermissions.ZoneView)
            .WithName("GetZoneTree")
            .WithSummary("Get project zone hierarchy")
            .WithDescription("Returns all zones for the specified project ordered by depth, sort order, and code. Requires core.zone.view.");

        // POST /api/v1/core/projects/{id}/zones - Create zone under project
        projectGroup.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IZoneService service,
                Guid id,
                CreateZoneRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ZoneManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (request.ProjectId != Guid.Empty && request.ProjectId != id)
                {
                    return FromError(Construction.Kernel.Error.Validation(
                        "core.project_id_mismatch",
                        "Route project ID does not match request projectId."));
                }

                var effectiveRequest = request.ProjectId == Guid.Empty
                    ? request with { ProjectId = id }
                    : request;

                var result = await service.CreateAsync(actorId, effectiveRequest, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/zones/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ZoneManage)
            .WithName("CreateZone")
            .WithSummary("Create a project zone")
            .WithDescription("Creates a new geographical zone (depth 1-5) within a project. Requires core.zone.manage.");

        // POST /api/v1/core/projects/{id}/zones:generate-floors
        endpoints.MapPost("/api/v1/core/projects/{id:guid}/zones:generate-floors", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IZoneService service,
                Guid id,
                GenerateFloorsRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ZoneManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.GenerateFloorsAsync(actorId, id, request, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .WithTags("Core Zones")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.ZoneManage)
            .WithName("GenerateFloorZones")
            .WithSummary("Generate floor zones under a building")
            .WithDescription("Creates basement, floor and roof zones under a building zone. Requires core.zone.manage.");

        var zoneGroup = endpoints.MapGroup("/api/v1/core/zones")
            .WithTags("Core Zones")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // GET /api/v1/core/zones/{zid} - Get single zone
        zoneGroup.MapGet("/{zid:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IZoneService service,
                Guid zid,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(zid, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var access = await projectContext.EnsureAccessAsync(result.Value.ProjectId, isWrite: false, CorePermissions.ZoneView, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                return CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion);
            })
            .RequireAuthorization(CorePermissions.ZoneView)
            .WithName("GetZone")
            .WithSummary("Get zone details")
            .WithDescription("Retrieves a single zone by ID. Requires core.zone.view.");

        // PATCH /api/v1/core/zones/{zid} - Rename zone (If-Match required)
        zoneGroup.MapPatch("/{zid:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IZoneService service,
                IIfMatchAccessor ifMatch,
                Guid zid,
                RenameZoneRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(zid, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.ZoneManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.RenameAsync(
                        zid, request.NameAr, request.NameEn, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ZoneManage)
            .WithIfMatchRequired()
            .WithName("RenameZone")
            .WithSummary("Rename a project zone")
            .WithDescription("Updates Arabic/English names for a zone. Requires core.zone.manage and If-Match header.");

        // POST /api/v1/core/zones/{zid}/archive - Archive zone
        zoneGroup.MapPost("/{zid:guid}/archive", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IZoneService service,
                IIfMatchAccessor ifMatch,
                Guid zid,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(zid, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.ZoneManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ArchiveAsync(zid, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ZoneManage)
            .WithName("ArchiveZone")
            .WithSummary("Archive a project zone")
            .WithDescription("Archives a zone if it has no active child zones. Requires core.zone.manage.");

        // POST /api/v1/core/zones/{zid}/move - Move zone to another parent / sort order
        zoneGroup.MapPost("/{zid:guid}/move", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IZoneService service,
                IIfMatchAccessor ifMatch,
                Guid zid,
                MoveZoneRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(zid, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.ZoneManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.MoveAsync(zid, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ZoneManage)
            .WithName("MoveZone")
            .WithSummary("Move a project zone")
            .WithDescription("Moves a zone under a new parent and updates materialized path/depth. Fails if cycle, depth > 5, or used by active work packages. Requires core.zone.manage.");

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
