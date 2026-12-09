using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Application.Operators;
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

        // PLT-111: Public plan catalogue for prospective customers before registration.
        endpoints.MapGet("/api/v1/platform/plans", async (
                IOperatorCatalogService catalogService,
                CancellationToken cancellationToken) =>
            {
                var plans = await catalogService.ListPublicPlansAsync(cancellationToken);
                return Results.Ok(plans);
            })
            .AllowAnonymous()
            .WithTags("Platform Entitlements")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
            .WithName("GetPublicPlans")
            .WithSummary("Get publicly available subscription plans")
            .WithDescription("Returns subscription plans currently available for new subscriptions and their included modules.");

        return endpoints;
    }
}
