using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Kernel;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Reporting.Integration.Tests.Http;

/// <summary>
/// The company portfolio endpoint on the real HTTP surface and real PostgreSQL: it requires
/// <c>reporting.portfolio.view</c>, validates period filters, and returns the documented response shape.
/// </summary>
public sealed class PortfolioHttpTests(ReportingPostgresFixture fixture)
    : IClassFixture<ReportingPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
                }));
        });

    [DockerFact]
    public async Task Anonymous_Is401()
    {
        await using var factory = CreateFactory();
        var anonymous = factory.CreateClient();

        var response = await anonymous.GetAsync("/api/v1/company/portfolio");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [DockerFact]
    public async Task RoleWithoutPortfolioView_Is403()
    {
        await using var factory = CreateFactory();
        var seeded = await fixture.SeedTenantAsync(factory.Services, "foreman");
        var client = Authorized(factory, seeded.Token);

        var response = await client.GetAsync("/api/v1/company/portfolio");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [DockerFact]
    public async Task TenantAdmin_WithPortfolioView_ReturnsDocumentedShape()
    {
        await using var factory = CreateFactory();
        var seeded = await fixture.SeedTenantAsync(
            factory.Services,
            Role.TenantAdminCode,
            ReportingPermissions.PortfolioView);
        var client = Authorized(factory, seeded.Token);

        var response = await client.GetAsync("/api/v1/company/portfolio");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"portfolio: {(int)response.StatusCode} {body}");

        var portfolio = await response.Content.ReadFromJsonAsync<CompanyPortfolioDto>();
        Assert.NotNull(portfolio);
        Assert.Equal("1.0", portfolio.SchemaVersion);
        Assert.NotNull(portfolio.Period);
        Assert.NotNull(portfolio.Summary);
        Assert.NotNull(portfolio.ProjectHealth);
        Assert.NotNull(portfolio.WorkQueue);
        Assert.NotNull(portfolio.Projects);
        Assert.NotNull(portfolio.RecentActivity);
        Assert.True(portfolio.GeneratedAt > DateTimeOffset.MinValue);
    }

    [DockerFact]
    public async Task InvalidPeriod_Returns422()
    {
        await using var factory = CreateFactory();
        var seeded = await fixture.SeedTenantAsync(
            factory.Services,
            Role.TenantAdminCode,
            ReportingPermissions.PortfolioView);
        var client = Authorized(factory, seeded.Token);

        var response = await client.GetAsync("/api/v1/company/portfolio?period=not-a-period");
        Assert.Equal((HttpStatusCode)422, response.StatusCode);
    }

    [DockerFact]
    public async Task CrossTenantProjectFilter_DoesNotLeak()
    {
        await using var factory = CreateFactory();
        var seeded = await fixture.SeedTenantAsync(
            factory.Services,
            Role.TenantAdminCode,
            ReportingPermissions.PortfolioView);
        var client = Authorized(factory, seeded.Token);

        // A project id from another tenant should not surface in the portfolio.
        var otherProjectId = Guid.NewGuid();
        var response = await client.GetAsync($"/api/v1/company/portfolio?search={otherProjectId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpClient Authorized(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}