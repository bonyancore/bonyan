using System.Globalization;
using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.SavedViews;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api;

/// <summary>PLT-217 / PLT-226/227 user saved views CRUD endpoints.</summary>
public static class SavedViewEndpoints
{
    public sealed record SetSavedViewDefaultRequest(bool IsDefault = true);

    public static IEndpointRouteBuilder MapSavedViewEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/saved-views")
            .WithTags("Platform Saved Views")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("", async (
                HttpContext httpContext,
                ISavedViewService service,
                ITenantSetter tenantSetter,
                string? module,
                string? viewKey,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await service.ListAsync(tenantId, actorId, module, viewKey, cancellationToken);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Disabled)
            .WithName("ListSavedViews")
            .Produces<SavedViewListResponse>()
            .WithSummary("List the caller's personal and tenant-shared saved views")
            .WithDescription("Tenant-scoped; returns personal views owned by the caller and shared views within the same tenant, optionally filtered by module and viewKey.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                ISavedViewService service,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await service.GetAsync(tenantId, actorId, id, cancellationToken);
                if (result.IsFailure)
                {
                    return PlatformApiResults.FromError(result.Error);
                }

                SetEtag(httpContext, result.Value.RowVersion);
                return Results.Ok(result.Value);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Disabled)
            .WithName("GetSavedView")
            .Produces<SavedViewDto>()
            .WithSummary("Get a saved view by ID")
            .WithDescription("Accessible to the view owner or any tenant user when isShared is true.");

        group.MapPost("", async (
                HttpContext httpContext,
                ISavedViewService service,
                ITenantSetter tenantSetter,
                CreateSavedViewRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await service.CreateAsync(tenantId, actorId, request, cancellationToken);
                if (result.IsFailure)
                {
                    return PlatformApiResults.FromError(result.Error);
                }

                SetEtag(httpContext, result.Value.RowVersion);
                return Results.Created($"/api/v1/platform/saved-views/{result.Value.Id}", result.Value);
            })
            .RequireAuthorization()
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Optional))
            .WithName("CreateSavedView")
            .Produces<SavedViewDto>(StatusCodes.Status201Created)
            .WithSummary("Create a saved view")
            .WithDescription("Creates a personal or tenant-shared saved view scoped by module and viewKey.");

        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                ISavedViewService service,
                ITenantSetter tenantSetter,
                Guid id,
                UpdateSavedViewRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetOptionalIfMatch(httpContext, out var expectedVersion, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await service.UpdateAsync(
                    tenantId, actorId, id, request, expectedVersion, cancellationToken);
                if (result.IsFailure)
                {
                    return PlatformApiResults.FromError(result.Error);
                }

                SetEtag(httpContext, result.Value.RowVersion);
                return Results.Ok(result.Value);
            })
            .RequireAuthorization()
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Optional))
            .WithName("UpdateSavedView")
            .Produces<SavedViewDto>()
            .WithSummary("Update an owned saved view")
            .WithDescription("Updates name, state JSON, sharing flag, or default status. Only the view owner may modify it.");

        group.MapPost("/{id:guid}/default", async (
                HttpContext httpContext,
                ISavedViewService service,
                ITenantSetter tenantSetter,
                Guid id,
                SetSavedViewDefaultRequest? request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await service.SetDefaultAsync(
                    tenantId, actorId, id, request?.IsDefault ?? true, cancellationToken);
                if (result.IsFailure)
                {
                    return PlatformApiResults.FromError(result.Error);
                }

                SetEtag(httpContext, result.Value.RowVersion);
                return Results.Ok(result.Value);
            })
            .RequireAuthorization()
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Optional))
            .WithName("SetSavedViewDefault")
            .Produces<SavedViewDto>()
            .WithSummary("Toggle default status on an owned saved view")
            .WithDescription("Marks or clears the caller's default view for the view's module and viewKey.");

        group.MapDelete("/{id:guid}", async (
                HttpContext httpContext,
                ISavedViewService service,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await service.DeleteAsync(tenantId, actorId, id, cancellationToken);
                return result.IsSuccess
                    ? Results.NoContent()
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization()
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Optional))
            .WithName("DeleteSavedView")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Delete an owned saved view")
            .WithDescription("Only the saved view owner may delete it.");

        return endpoints;
    }

    private static void SetEtag(HttpContext httpContext, int rowVersion) =>
        httpContext.Response.Headers["ETag"] = $"\"{rowVersion.ToString(CultureInfo.InvariantCulture)}\"";

    private static bool TryGetOptionalIfMatch(HttpContext httpContext, out int? version, out IResult? failure)
    {
        version = null;
        failure = null;
        var raw = httpContext.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            trimmed = trimmed[1..^1];
        }

        if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
        {
            failure = PlatformApiResults.FromError(Error.PreconditionFailed(
                PlatformErrorCodes.PreconditionFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionFailed)));
            return false;
        }

        version = parsed;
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
