using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Entitlements;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api.Endpoints;

/// <summary>
/// Tenant entitlement snapshot endpoint (Spec 17 §4.4, §7, PLT-110).
/// Requires authentication (any authenticated tenant user) so the web/mobile client can render enabled modules.
/// </summary>
public static class EntitlementEndpoints
{
    public static IEndpointRouteBuilder MapEntitlementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/entitlements")
            .WithTags("Platform Entitlements")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("/me", async (
                HttpContext httpContext,
                IEntitlementService entitlementService,
                CancellationToken cancellationToken) =>
            {
                var tenantClaim = httpContext.User.FindFirstValue("tid");
                if (!Guid.TryParse(tenantClaim, out var tenantId) || tenantId == Guid.Empty)
                {
                    return Results.Forbid();
                }

                var snapshot = await entitlementService.GetSnapshotAsync(tenantId, cancellationToken);
                return Results.Ok(snapshot);
            })
            .RequireAuthorization()
            .WithName("GetMyEntitlements")
            .WithSummary("Get the current tenant's module entitlement snapshot")
            .WithDescription("Returns sections, module catalogue metadata, effective statuses, features, and limits for the authenticated tenant.");

        return endpoints;
    }
}
