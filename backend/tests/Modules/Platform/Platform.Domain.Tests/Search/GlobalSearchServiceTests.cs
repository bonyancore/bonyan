using Construction.Platform.Contracts.Search;
using Construction.Platform.Infrastructure.Search;
using Xunit;

namespace Construction.Platform.Domain.Tests.Search;

public sealed class GlobalSearchServiceTests
{
    [Fact]
    public async Task Empty_or_short_query_returns_empty()
    {
        var provider = new InMemorySearchProvider("platform");
        var service = new GlobalSearchService([provider]);
        var tenant = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var result = await service.SearchAsync(tenant, actor, new SearchQuery("a"));
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
    }

    [Fact]
    public async Task Fan_out_aggregates_across_providers()
    {
        var p1 = new InMemorySearchProvider("platform");
        var p2 = new InMemorySearchProvider("cash");
        var tenant = Guid.NewGuid();
        var actor = Guid.NewGuid();
        p1.Add(tenant, new SearchHit("platform", "platform.task", Guid.NewGuid(), "Alpha task", null, "T-1", "/tasks/1", UpdatedAt: DateTimeOffset.UtcNow));
        p2.Add(tenant, new SearchHit("cash", "cash.receivable", Guid.NewGuid(), "Alpha receivable", null, "R-1", "/cash/1", UpdatedAt: DateTimeOffset.UtcNow));

        var service = new GlobalSearchService([p1, p2]);
        var result = await service.SearchAsync(tenant, actor, new SearchQuery("Alpha"));
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.CountsByModule, kv => kv.Key == "platform");
        Assert.Contains(result.CountsByModule, kv => kv.Key == "cash");
    }

    [Fact]
    public async Task Tenant_scoping_excludes_other_tenants()
    {
        var provider = new InMemorySearchProvider("platform");
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var actor = Guid.NewGuid();
        provider.Add(tenantA, new SearchHit("platform", "platform.task", Guid.NewGuid(), "Shared title", null, null, "/x"));
        provider.Add(tenantB, new SearchHit("platform", "platform.task", Guid.NewGuid(), "Shared title", null, null, "/y"));

        var service = new GlobalSearchService([provider]);
        var result = await service.SearchAsync(tenantA, actor, new SearchQuery("Shared"));
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task Per_provider_cap_is_enforced()
    {
        var provider = new InMemorySearchProvider("platform");
        var tenant = Guid.NewGuid();
        var actor = Guid.NewGuid();
        for (var i = 0; i < 25; i++)
        {
            provider.Add(tenant, new SearchHit("platform", "platform.task", Guid.NewGuid(), $"Item {i}", null, null, "/x", UpdatedAt: DateTimeOffset.UtcNow));
        }

        var service = new GlobalSearchService([provider]);
        var result = await service.SearchAsync(tenant, actor, new SearchQuery("Item", PerProviderLimit: 5));
        Assert.Equal(5, result.Items.Count);
    }

    [Fact]
    public async Task Module_filter_restricts_providers()
    {
        var p1 = new InMemorySearchProvider("platform");
        var p2 = new InMemorySearchProvider("cash");
        var tenant = Guid.NewGuid();
        var actor = Guid.NewGuid();
        p1.Add(tenant, new SearchHit("platform", "platform.task", Guid.NewGuid(), "Alpha", null, null, "/x"));
        p2.Add(tenant, new SearchHit("cash", "cash.receivable", Guid.NewGuid(), "Alpha", null, null, "/y"));

        var service = new GlobalSearchService([p1, p2]);
        var result = await service.SearchAsync(tenant, actor, new SearchQuery("Alpha", Module: "cash"));
        Assert.Single(result.Items);
        Assert.Equal("cash", result.Items[0].Module);
    }

    [Fact]
    public async Task Empty_tenant_or_actor_returns_empty()
    {
        var provider = new InMemorySearchProvider("platform");
        var service = new GlobalSearchService([provider]);
        var result = await service.SearchAsync(Guid.Empty, Guid.NewGuid(), new SearchQuery("Alpha"));
        Assert.Empty(result.Items);
    }
}
