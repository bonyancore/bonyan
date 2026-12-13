using System.Net;
using System.Net.Http.Json;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Contracts;
using Construction.GoldenProject.Tests.Seed;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.GoldenProject.Tests;

[Collection(GoldenTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class GoldenSeedTests(GoldenFixture fixture)
{
    [DockerFact]
    public async Task Seeded_Project_IsActive_WithItsMasterData()
    {
        var golden = fixture.Tenant;
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(golden.TenantId));
        var core = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        var project = await core.Projects.AsNoTracking().SingleAsync(p => p.Id == golden.ProjectId);

        Assert.Equal("active", project.Status.ToString().ToLowerInvariant());
        Assert.Equal(GoldenData.Currency, project.ContractCurrency);
        Assert.Equal(2, await core.WorkPackages.CountAsync(w => w.ProjectId == golden.ProjectId));
        Assert.Equal(3, await core.Parties.CountAsync());
        Assert.Equal(2, await core.Materials.CountAsync());
    }

    [DockerFact]
    public async Task Plumbing_Budget_Is1200000_AndApproved()
    {
        using var client = Seeder.ClientFor(fixture.Tenant.TenantId, fixture.Tenant.Users["cost_qs_engineer"]);

        var budget = await client.GetFromJsonAsync<BudgetDto>($"/api/v1/cost/budgets/{fixture.Tenant.BudgetId}");

        Assert.NotNull(budget);
        Assert.Equal("approved", budget.Status);
        Assert.Equal(GoldenData.PlumbingBac, budget.TotalAmount);
        Assert.Equal(fixture.Tenant.PlumbingWorkPackageId, Assert.Single(budget.Lines).WorkPackageId);
    }

    [DockerFact]
    public async Task Seed_Twice_ChangesNothing()
    {
        var before = await CountRowsAsync();

        var again = await Seeder.SeedAsync();

        Assert.Equal(fixture.Tenant.ProjectId, again.ProjectId);
        Assert.Equal(fixture.Tenant.BudgetId, again.BudgetId);
        Assert.Equal(before, await CountRowsAsync());
    }

    [DockerFact]
    public async Task Superintendent_CannotRead_TheBudget()
    {
        using var client = Seeder.ClientFor(fixture.Tenant.TenantId, fixture.Tenant.Users["superintendent"]);

        var response = await client.GetAsync($"/api/v1/cost/budgets/{fixture.Tenant.BudgetId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [DockerFact]
    public async Task OtherTenant_CannotSee_GoldenData()
    {
        var (tenantId, users) = await Seeder.ProvisionTenantAsync(
            "other-" + Guid.NewGuid().ToString("N")[..6], ["tenant_admin"]);
        using var client = Seeder.ClientFor(tenantId, users["tenant_admin"]);

        var budget = await client.GetAsync($"/api/v1/cost/budgets/{fixture.Tenant.BudgetId}");
        var project = await client.GetAsync($"/api/v1/core/projects/{fixture.Tenant.ProjectId}");

        Assert.Equal(HttpStatusCode.NotFound, budget.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, project.StatusCode);
    }

    private GoldenTenantSeeder Seeder => new(fixture.Factory);

    /// <summary>Row counts read as the database owner, across tenants.</summary>
    private async Task<string> CountRowsAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT concat_ws(',',
                (SELECT count(*) FROM platform.tenants),
                (SELECT count(*) FROM core.projects),
                (SELECT count(*) FROM core.parties),
                (SELECT count(*) FROM core.materials),
                (SELECT count(*) FROM cost.budgets),
                (SELECT count(*) FROM platform.outbox))
            """,
            connection);

        return (string)(await command.ExecuteScalarAsync())!;
    }
}
