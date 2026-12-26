using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Construction.Tenant.Isolation.Tests;

/// <summary>
/// Always-on architecture guard ensuring every registered GET endpoint in Construction.Api is
/// classified in <see cref="EndpointCoverageRegistry"/> and bound to executable isolation tests.
/// Runs purely in-memory without Docker or PostgreSQL by removing background hosted services.
/// </summary>
public sealed class EndpointCoverageGuardTests
{
    private sealed class EndpointInspectionFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=5432;Database=unused_guard;Username=unused;Password=unused",
                    ["Modules:Reporting"] = "true"
                }));

            builder.ConfigureServices(services =>
            {
                // Prevent DB-dependent hosted services (e.g. ImportTypeSynchronizer) from opening connections.
                services.RemoveAll<IHostedService>();
            });
        }
    }

    [Fact]
    public void EveryRegisteredGetEndpoint_IsUnambiguouslyClassified_AndBoundToExecutableCoverage()
    {
        using var factory = new EndpointInspectionFactory();
        var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();

        var discoveredGetEndpoints = dataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Where(ep =>
            {
                var methods = ep.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
                return methods is not null &&
                       methods.Any(m => string.Equals(m, "GET", StringComparison.OrdinalIgnoreCase));
            })
            .Select(ep =>
            {
                var route = EndpointRegistryEntry.NormalizeRoutePattern(ep.RoutePattern.RawText);
                var name = ep.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
                    ?? ep.DisplayName
                    ?? string.Empty;
                return (Endpoint: ep, Identity: new EndpointIdentity("GET", route, name));
            })
            .ToList();

        // 1. Fail on duplicate composite identities in EndpointDataSource.
        var duplicateRuntimeIdentities = discoveredGetEndpoints
            .GroupBy(x => x.Identity)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key.HttpMethod} {g.Key.NormalizedRoutePattern} ({g.Key.EndpointName}) x{g.Count()}")
            .ToList();

        Assert.True(
            duplicateRuntimeIdentities.Count == 0,
            "Duplicate runtime GET endpoint identities detected: " + string.Join("; ", duplicateRuntimeIdentities));

        // 2. Fail on shared route patterns unless each endpoint has a distinct non-empty EndpointName.
        var ambiguousSharedRoutes = discoveredGetEndpoints
            .GroupBy(x => x.Identity.NormalizedRoutePattern, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Where(g => g.Any(x => string.IsNullOrWhiteSpace(
                            x.Endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName))
                        || g.Select(x => x.Identity.EndpointName).Distinct(StringComparer.Ordinal).Count() != g.Count())
            .Select(g => g.Key)
            .ToList();

        Assert.True(
            ambiguousSharedRoutes.Count == 0,
            "Ambiguous shared GET route patterns detected: " + string.Join(", ", ambiguousSharedRoutes));

        // 3. Fail on duplicate identities in EndpointCoverageRegistry.
        var duplicateRegistryIdentities = EndpointCoverageRegistry.Entries
            .GroupBy(e => e.Identity)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key.HttpMethod} {g.Key.NormalizedRoutePattern} ({g.Key.EndpointName}) x{g.Count()}")
            .ToList();

        Assert.True(
            duplicateRegistryIdentities.Count == 0,
            "Duplicate EndpointCoverageRegistry identities detected: " + string.Join("; ", duplicateRegistryIdentities));

        // 4. Strict 1:1 bijection between discovered GET endpoints and EndpointCoverageRegistry.
        var runtimeSet = discoveredGetEndpoints.Select(x => x.Identity).ToHashSet();
        var registrySet = EndpointCoverageRegistry.Entries.Select(e => e.Identity).ToHashSet();

        var missingFromRegistry = runtimeSet
            .Except(registrySet)
            .Select(id => $"{id.HttpMethod} {id.NormalizedRoutePattern} ({id.EndpointName})")
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        var staleInRegistry = registrySet
            .Except(runtimeSet)
            .Select(id => $"{id.HttpMethod} {id.NormalizedRoutePattern} ({id.EndpointName})")
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            missingFromRegistry.Count == 0 && staleInRegistry.Count == 0,
            $"GET endpoint registry mismatch (runtime={runtimeSet.Count}, registry={registrySet.Count}). " +
            $"Missing from registry: [{string.Join("; ", missingFromRegistry)}]. " +
            $"Stale in registry: [{string.Join("; ", staleInRegistry)}].");

        // 5. Verify non-tenant endpoints have explicit, structurally valid exclusion reasons and
        // tenant-scoped endpoints are bound to ApiTenantIsolationTests (strict 1:1 bijection, no hardcoded count).
        var allowedGlobalOrPublicRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "/health",
            "/health/live",
            "/health/ready",
            "/openapi/{documentname}.json",
            "/api/v1/platform/plans"
        };

        var endpointByIdentity = discoveredGetEndpoints.ToDictionary(x => x.Identity, x => x.Endpoint);
        var classificationErrors = new List<string>();

        foreach (var entry in EndpointCoverageRegistry.Entries)
        {
            var ep = endpointByIdentity[entry.Identity];
            if (entry.RequiresTenantIsolationTest)
            {
                if (!string.IsNullOrWhiteSpace(entry.ExclusionReason))
                {
                    classificationErrors.Add($"{entry.NormalizedRoutePattern}: tenant-scoped entry must not set ExclusionReason.");
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(entry.ExclusionReason))
                {
                    classificationErrors.Add($"{entry.NormalizedRoutePattern}: non-tenant endpoint missing ExclusionReason.");
                }

                if (entry.Classification == EndpointClassification.OperatorOnly)
                {
                    if (!entry.Identity.NormalizedRoutePattern.StartsWith("/operator/", StringComparison.OrdinalIgnoreCase))
                    {
                        classificationErrors.Add($"{entry.NormalizedRoutePattern}: OperatorOnly classification requires /operator/ route prefix.");
                    }

                    if (ep.Metadata.GetMetadata<IAllowAnonymous>() is not null)
                    {
                        classificationErrors.Add($"{entry.NormalizedRoutePattern}: OperatorOnly endpoint must not allow anonymous access.");
                    }

                    var authPolicies = ep.Metadata.GetOrderedMetadata<IAuthorizeData>()
                        .Select(a => a.Policy)
                        .Where(p => !string.IsNullOrWhiteSpace(p))
                        .ToList();

                    if (!authPolicies.Any(p => p!.StartsWith("operator.", StringComparison.OrdinalIgnoreCase)))
                    {
                        classificationErrors.Add($"{entry.NormalizedRoutePattern}: OperatorOnly endpoint must require an explicit operator.* authorization policy.");
                    }
                }
                else if (entry.Classification == EndpointClassification.GlobalOrPublic)
                {
                    if (!allowedGlobalOrPublicRoutes.Contains(entry.Identity.NormalizedRoutePattern))
                    {
                        classificationErrors.Add($"{entry.NormalizedRoutePattern}: unapproved GlobalOrPublic exclusion.");
                    }

                    if (string.Equals(entry.Identity.NormalizedRoutePattern, "/api/v1/platform/plans", StringComparison.OrdinalIgnoreCase)
                        && ep.Metadata.GetMetadata<IAllowAnonymous>() is null)
                    {
                        classificationErrors.Add($"{entry.NormalizedRoutePattern}: GlobalOrPublic plan catalogue must carry AllowAnonymous metadata.");
                    }
                }
            }
        }

        Assert.True(
            classificationErrors.Count == 0,
            "Endpoint classification/exclusion validation failed: " + string.Join("; ", classificationErrors));

        var requiredApiRoutes = EndpointCoverageRegistry.Entries
            .Where(e => e.RequiresTenantIsolationTest)
            .Select(e => e.Identity.NormalizedRoutePattern)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(requiredApiRoutes);

        var missingTestBindings = requiredApiRoutes
            .Except(ApiTenantIsolationTests.CoveredRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        var extraTestBindings = ApiTenantIsolationTests.CoveredRoutes
            .Except(requiredApiRoutes, StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            missingTestBindings.Count == 0 && extraTestBindings.Count == 0,
            $"Executable API isolation test coverage mismatch. " +
            $"Missing test cases: [{string.Join(", ", missingTestBindings)}]. " +
            $"Extra test cases: [{string.Join(", ", extraTestBindings)}].");
    }
}
