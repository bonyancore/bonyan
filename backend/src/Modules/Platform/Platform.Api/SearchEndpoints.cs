using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Search;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api;

/// <summary>PLT-217 / PLT-223 global tenant-scoped search endpoint.</summary>
public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/search")
            .WithTags("Platform Search")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("", async (
                HttpContext httpContext,
                IGlobalSearchService searchService,
                ITenantSetter tenantSetter,
                string? q,
                string? module,
                Guid? projectId,
                int? limit,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (limit is < 1 or > SearchQueryLimits.MaxPerProviderLimit)
                {
                    return PlatformApiResults.FromError(Error.Validation(
                        PlatformErrorCodes.SearchLimitInvalid,
                        PlatformErrorCodes.English(PlatformErrorCodes.SearchLimitInvalid)));
                }

                if (q is not null && q.Trim().Length > SearchQueryLimits.MaxQueryLength)
                {
                    return PlatformApiResults.FromError(Error.Validation(
                        PlatformErrorCodes.SearchQueryInvalid,
                        PlatformErrorCodes.English(PlatformErrorCodes.SearchQueryInvalid)));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await searchService.SearchAsync(
                    tenantId,
                    actorId,
                    new SearchQuery(
                        q ?? string.Empty,
                        limit ?? SearchQueryLimits.DefaultPerProviderLimit,
                        module,
                        projectId),
                    cancellationToken);

                return Results.Ok(result);
            })
            .RequireAuthorization()
            .WithMetadata(IdempotencyMetadata.Disabled)
            .WithName("GlobalSearch")
            .Produces<GlobalSearchResult>()
            .WithSummary("Search across accessible records in the authenticated tenant")
            .WithDescription(
                "Tenant-scoped, permission- and project-visibility-filtered global search across registered modules. Queries shorter than 2 characters return an empty result.");

        return endpoints;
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
