using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Operators;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api.Endpoints;

/// <summary>
/// Control-plane operator APIs (Spec 00 §3.8, Spec 01 §7.1, Spec 17 §7, §10, PLT-111).
/// Strictly uses <c>aud=operator</c> JWT with mandatory TOTP MFA; DevHeader bypass is never permitted.
/// </summary>
public static class OperatorEndpoints
{
    public static IEndpointRouteBuilder MapOperatorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var authGroup = endpoints.MapGroup("/operator/v1/auth")
            .WithTags("Operator Auth")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Disabled));

        authGroup.MapPost("/mfa/enroll", async (
                OperatorMfaEnrollRequest request,
                IOperatorAuthService authService,
                CancellationToken cancellationToken) =>
            {
                var result = await authService.EnrollMfaAsync(request, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .AllowAnonymous()
            .RequireRateLimiting("operator-auth")
            .WithName("OperatorEnrollMfa");

        authGroup.MapPost("/mfa/activate", async (
                OperatorMfaActivateRequest request,
                IOperatorAuthService authService,
                CancellationToken cancellationToken) =>
            {
                var result = await authService.ActivateMfaAsync(request, cancellationToken);
                return result.IsSuccess ? Results.NoContent() : PlatformApiResults.FromError(result.Error);
            })
            .AllowAnonymous()
            .RequireRateLimiting("operator-auth")
            .WithName("OperatorActivateMfa");

        authGroup.MapPost("/login", async (
                OperatorLoginRequest request,
                IOperatorAuthService authService,
                CancellationToken cancellationToken) =>
            {
                var result = await authService.LoginAsync(request, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .AllowAnonymous()
            .RequireRateLimiting("operator-auth")
            .WithName("OperatorLogin");

        var group = endpoints.MapGroup("/operator/v1")
            .WithTags("Operator Control Plane")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        // Tenants
        group.MapGet("/tenants", async (
                IOperatorTenantService tenantService,
                CancellationToken cancellationToken) =>
            {
                var tenants = await tenantService.ListTenantsAsync(cancellationToken);
                return Results.Ok(tenants);
            })
            .RequireAuthorization(OperatorPermissionCatalog.TenantRead)
            .WithName("OperatorListTenants");

        group.MapGet("/tenants/{id:guid}", async (
                Guid id,
                IOperatorTenantService tenantService,
                CancellationToken cancellationToken) =>
            {
                var result = await tenantService.GetTenantAsync(id, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.TenantRead)
            .WithName("OperatorGetTenant");

        group.MapPost("/tenants", async (
                HttpContext httpContext,
                CreateTenantRequest request,
                IOperatorTenantService tenantService,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await tenantService.CreateTenantAsync(request, operatorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/operator/v1/tenants/{result.Value.TenantId}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.TenantCreate)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorCreateTenant");

        group.MapPost("/tenants/{id:guid}/retry-provisioning", async (
                Guid id,
                HttpContext httpContext,
                IOperatorTenantService tenantService,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                RetryProvisioningRequest? request = null;
                if (httpContext.Request.ContentLength is > 0 || httpContext.Request.HasJsonContentType())
                {
                    request = await httpContext.Request.ReadFromJsonAsync<RetryProvisioningRequest>(cancellationToken);
                }

                var result = await tenantService.RetryProvisioningAsync(id, operatorId, request, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.TenantCreate)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorRetryTenantProvisioning");

        // Entitlements & Two-Phase Plan Changes
        group.MapPost("/tenants/{id:guid}/entitlements", async (
                Guid id,
                HttpContext httpContext,
                GrantTenantEntitlementRequest request,
                IOperatorPlanAndEntitlementService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await service.GrantEntitlementAsync(id, request, operatorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.EntitlementGrant)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorGrantEntitlement");

        group.MapPost("/tenants/{id:guid}/entitlements/{moduleCode}/change-plan", async (
                Guid id,
                string moduleCode,
                HttpContext httpContext,
                ChangeModuleSubPlanRequest request,
                IOperatorPlanAndEntitlementService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await service.ChangeModuleSubPlanAsync(id, moduleCode, request, operatorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.EntitlementGrant)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorChangeModuleSubPlan");

        group.MapPost("/tenants/{id:guid}/plan", async (
                Guid id,
                HttpContext httpContext,
                ChangeTenantPlanRequest request,
                IOperatorPlanAndEntitlementService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await service.ChangeTenantPlanAsync(id, request, operatorId, cancellationToken);
                if (result.IsFailure)
                {
                    return PlatformApiResults.FromError(result.Error);
                }

                return result.Value.Status == PlanChangeOutcomeStatus.PendingConfirmation
                    ? Results.Accepted($"/operator/v1/tenants/{id}/plan", result.Value)
                    : Results.Ok(result.Value);
            })
            .RequireAuthorization(OperatorPermissionCatalog.EntitlementGrant)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorChangeTenantPlan");

        group.MapPost("/tenants/{id:guid}/plan/confirm-downgrade", async (
                Guid id,
                HttpContext httpContext,
                ConfirmPlanDowngradeRequest request,
                IOperatorPlanAndEntitlementService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await service.ConfirmPlanDowngradeAsync(id, request, operatorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.EntitlementGrant)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorConfirmPlanDowngrade");

        // Catalogue & Plans
        group.MapGet("/catalog", async (
                IOperatorCatalogService catalogService,
                CancellationToken cancellationToken) =>
            {
                var catalog = await catalogService.GetCatalogAsync(cancellationToken);
                return Results.Ok(catalog);
            })
            .RequireAuthorization(OperatorPermissionCatalog.TenantRead)
            .WithName("OperatorGetCatalog");

        group.MapGet("/plans", async (
                IOperatorCatalogService catalogService,
                CancellationToken cancellationToken) =>
            {
                var plans = await catalogService.ListOperatorPlansAsync(cancellationToken);
                return Results.Ok(plans);
            })
            .RequireAuthorization(OperatorPermissionCatalog.TenantRead)
            .WithName("OperatorListPlans");

        group.MapPost("/plans", async (
                HttpContext httpContext,
                CreatePlanRequest request,
                IOperatorCatalogService catalogService,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await catalogService.CreatePlanAsync(request, operatorId, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/operator/v1/plans/{result.Value.Code}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.CatalogManage)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorCreatePlan");

        group.MapPatch("/plans/{code}", async (
                string code,
                HttpContext httpContext,
                UpdatePlanRequest request,
                IOperatorCatalogService catalogService,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetOperatorId(httpContext.User, out var operatorId))
                {
                    return Results.Forbid();
                }

                var result = await catalogService.UpdatePlanAsync(code, request, operatorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(OperatorPermissionCatalog.CatalogManage)
            .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Required))
            .WithName("OperatorUpdatePlan");

        return endpoints;
    }

    private static bool TryGetOperatorId(ClaimsPrincipal principal, out Guid operatorId)
    {
        operatorId = Guid.Empty;
        var claim = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(claim, out operatorId) && operatorId != Guid.Empty;
    }
}
