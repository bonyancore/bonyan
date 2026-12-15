using System.Net;
using System.Net.Http.Headers;
using Construction.Core.Contracts;
using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// COR-102 over real HTTP and PostgreSQL (RLS on): running the seed stores the default
/// activities of every trade, and a second run does not duplicate them (Spec 02 §4.3.2).
/// </summary>
public sealed class TradeDefaultActivitySeedTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly string[] PlumbingActivities =
        ["First-fix drainage", "First-fix supply", "Pressure test", "Fixtures", "Final test"];

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    ["Core:Parties:BankAccountFingerprintKey"] = "integration-test-fingerprint-key-0123456789abcdef",
                }));
        });

    private static async Task<int> CountActivitiesAsync(
        WebApplicationFactory<Program> factory, Guid tenantId)
    {
        var tenant = TenantId.From(tenantId);
        using var scope = factory.Services.CreateScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantSetter>().BeginScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return await db.TradeDefaultActivities.CountAsync();
    }

    [Fact]
    public async Task Seed_StoresEveryDefaultActivityAndRerunsCleanly()
    {
        using var factory = CreateFactory();
        var (tenantId, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.SeedRun);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var first = await client.PostAsync("/api/v1/core/seed:run", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var expected = SeedCatalog.TradeActivities.Values.Sum(activities => activities.Count);
        Assert.Equal(expected, await CountActivitiesAsync(factory, tenantId));

        var second = await client.PostAsync("/api/v1/core/seed:run", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(expected, await CountActivitiesAsync(factory, tenantId));
    }

    [Fact]
    public async Task Seed_PlumbingActivitiesFollowTheSpecOrder()
    {
        using var factory = CreateFactory();
        var (tenantId, _, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.SeedRun);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/v1/core/seed:run", null)).StatusCode);

        var tenant = TenantId.From(tenantId);
        using var scope = factory.Services.CreateScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantSetter>().BeginScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var tradeId = await db.Trades.Where(t => t.Code == "07").Select(t => t.Id).SingleAsync();
        var names = await db.TradeDefaultActivities
            .Where(a => a.TradeId == tradeId)
            .OrderBy(a => a.SortOrder)
            .Select(a => a.NameEn)
            .ToListAsync();

        Assert.Equal(PlumbingActivities, names);
    }
}
