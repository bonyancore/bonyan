using System.Net;
using Construction.Cost.Contracts;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Construction.Cost.Integration.Tests.Http;

/// <summary>
/// Route and policy wiring for the budget endpoints, without seeding: every mapped route must be
/// closed to anonymous callers (401), never 500, which is what a missing permission policy produces.
/// </summary>
public sealed class BudgetRouteWiringTests
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("ConnectionStrings__Default")
        ?? "Host=127.0.0.1;Port=5432;Database=construction;Username=app;Password=app_dev_pw";

    private static WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseConfiguration(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = ConnectionString
                }).Build());
        });

    [Fact]
    public void EveryBudgetPermission_IsInTheModuleCatalogue()
    {
        foreach (var code in new[]
                 {
                     CostPermissions.BudgetView, CostPermissions.BudgetCreate, CostPermissions.BudgetUpdate,
                     CostPermissions.BudgetSubmit, CostPermissions.BudgetCancel, CostPermissions.BudgetApprove,
                     CostPermissions.BudgetImport
                 })
        {
            Assert.Contains(code, ModulePermissionCatalog.All);
        }
    }

    [DockerFact]
    public async Task Anonymous_Requests_Are401_Never500()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var routes = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Get, $"/api/v1/cost/budgets/{Guid.NewGuid()}"),
            (HttpMethod.Post, "/api/v1/cost/budgets"),
            (HttpMethod.Put, $"/api/v1/cost/budgets/{Guid.NewGuid()}/lines"),
            (HttpMethod.Delete, $"/api/v1/cost/budgets/{Guid.NewGuid()}/lines/{Guid.NewGuid()}"),
            (HttpMethod.Post, $"/api/v1/cost/budgets/{Guid.NewGuid()}/submit"),
            (HttpMethod.Post, $"/api/v1/cost/budgets/{Guid.NewGuid()}/cancel"),
            (HttpMethod.Post, $"/api/v1/cost/budgets/{Guid.NewGuid()}/versions")
        };

        foreach (var (method, path) in routes)
        {
            var response = await client.SendAsync(new HttpRequestMessage(method, path));
            Assert.True(
                response.StatusCode == HttpStatusCode.Unauthorized,
                $"{method} {path} returned {(int)response.StatusCode}, expected 401");
        }
    }
}
