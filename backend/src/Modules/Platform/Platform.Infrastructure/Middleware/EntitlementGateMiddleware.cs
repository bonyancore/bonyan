using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Domain.Entitlements;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Middleware;

/// <summary>
/// Enforces Spec 17 §5.1, §6 BR-CTL-01, BR-CTL-03, BR-CTL-06:
/// Runs after <see cref="TenantSuspensionMiddleware"/> and before <c>UseAuthorization()</c>.
/// Evaluates the endpoint's <see cref="ModuleCodeEndpointMetadata"/> against <see cref="IEntitlementService"/>:
/// - Foundation modules (<c>platform</c>, <c>core</c>, <c>reporting_basic</c>) always pass (BR-CTL-01).
/// - <c>Active</c> / <c>Trial</c> allow reads and writes.
/// - <c>ReadOnly</c> (explicit or expired) allows safe reads (GET/HEAD/OPTIONS) and endpoints explicitly tagged
///   with <see cref="AllowReadOnlyExportEndpointMetadata"/>; blocks mutations with <c>403 platform.module_read_only</c>.
/// - <c>Suspended</c> blocks all requests with <c>403 platform.module_not_enabled</c>, except endpoints explicitly
///   tagged with <see cref="AllowSuspendedTenantExportEndpointMetadata"/> (BR-CTL-03).
/// - <c>NotEnabled</c> (missing row or future <c>starts_on</c>) blocks all requests with <c>403 platform.module_not_enabled</c>.
/// </summary>
public sealed class EntitlementGateMiddleware
{
    private readonly RequestDelegate _next;

    public EntitlementGateMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // 1. Bypass unauthenticated requests (login, refresh, health, OpenAPI, etc.)
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // 2. Inspect matched endpoint metadata (pass through non-route endpoints such as ASP.NET Core's 405 handler)
        var endpoint = context.GetEndpoint();
        if (endpoint is null || endpoint is not Microsoft.AspNetCore.Routing.RouteEndpoint)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var moduleMeta = endpoint.Metadata.GetMetadata<ModuleCodeEndpointMetadata>();
        if (moduleMeta is null || string.IsNullOrWhiteSpace(moduleMeta.ModuleCode))
        {
            // Defensive fail-closed if an authenticated route lacks module ownership metadata
            await WriteForbiddenProblemAsync(context, PlatformErrorCodes.ModuleNotEnabled).ConfigureAwait(false);
            return;
        }

        var moduleCode = moduleMeta.ModuleCode.Trim().ToLowerInvariant();

        // 3. Foundation modules are always enabled (BR-CTL-01)
        if (Release1ModuleCatalog.IsFoundationModule(moduleCode))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // 4. Resolve tenant ID from authenticated claims (fail closed if absent)
        var tenantClaim = context.User.FindFirst("tid")?.Value;
        if (!Guid.TryParse(tenantClaim, out var tenantId) || tenantId == Guid.Empty)
        {
            await WriteForbiddenProblemAsync(context, PlatformErrorCodes.ModuleNotEnabled).ConfigureAwait(false);
            return;
        }

        var entitlementService = context.RequestServices.GetRequiredService<IEntitlementService>();
        var effectiveStatus = await entitlementService
            .GetModuleStatusAsync(tenantId, moduleCode, context.RequestAborted)
            .ConfigureAwait(false);

        switch (effectiveStatus)
        {
            case EffectiveEntitlementStatus.Active:
            case EffectiveEntitlementStatus.Trial:
                await _next(context).ConfigureAwait(false);
                return;

            case EffectiveEntitlementStatus.ReadOnly:
                if (IsReadOnlyPermitted(context, endpoint))
                {
                    await _next(context).ConfigureAwait(false);
                    return;
                }

                await WriteForbiddenProblemAsync(context, PlatformErrorCodes.ModuleReadOnly).ConfigureAwait(false);
                return;

            case EffectiveEntitlementStatus.Suspended:
                if (endpoint.Metadata.GetMetadata<AllowSuspendedTenantExportEndpointMetadata>() is not null)
                {
                    await _next(context).ConfigureAwait(false);
                    return;
                }

                await WriteForbiddenProblemAsync(context, PlatformErrorCodes.ModuleNotEnabled).ConfigureAwait(false);
                return;

            case EffectiveEntitlementStatus.NotEnabled:
            default:
                await WriteForbiddenProblemAsync(context, PlatformErrorCodes.ModuleNotEnabled).ConfigureAwait(false);
                return;
        }
    }

    private static bool IsReadOnlyPermitted(HttpContext context, Endpoint endpoint)
    {
        if (HttpMethods.IsGet(context.Request.Method)
            || HttpMethods.IsHead(context.Request.Method)
            || HttpMethods.IsOptions(context.Request.Method))
        {
            return true;
        }

        return endpoint.Metadata.GetMetadata<AllowReadOnlyExportEndpointMetadata>() is not null;
    }

    private static async Task WriteForbiddenProblemAsync(HttpContext context, string errorCode)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/problem+json";

        var slug = errorCode.Replace('.', '/');
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = errorCode,
            Detail = PlatformErrorCodes.English(errorCode),
            Type = $"https://errors.constructionconnect.example/{slug}"
        };
        problem.Extensions["code"] = errorCode;

        await context.Response.WriteAsJsonAsync(problem, cancellationToken: context.RequestAborted).ConfigureAwait(false);
    }
}
