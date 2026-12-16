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
/// The KPI trends endpoint on the real HTTP surface and real PostgreSQL: it requires
/// <c>reporting.dashboard.view</c>, aligns each series with the weekly dates, and hides the money
/// series from callers without <c>reporting.dashboard.view_cost</c>.
/// </summary>
public sealed class KpiTrendsHttpTests(ReportingPostgresFixture fixture)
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
    public async Task Anonymous_Is401_AndRoleWithoutDashboardView_Is403()
    {
        await using var factory = CreateFactory();
        var anonymous = factory.CreateClient();

        var anonymousResponse = await anonymous.GetAsync(
            $"/api/v1/reporting/projects/{Guid.NewGuid()}/kpi-trends");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        var seeded = await fixture.SeedTenantAsync(factory.Services, "foreman");
        var client = Authorized(factory, seeded.Token);

        var forbidden = await client.GetAsync(
            $"/api/v1/reporting/projects/{seeded.ProjectId}/kpi-trends");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [DockerFact]
    public async Task ReturnsWeeklySeries_FromCostLedgerAndApprovalHistory()
    {
        await using var factory = CreateFactory();
        var seeded = await fixture.SeedTenantAsync(
            factory.Services,
            Role.TenantAdminCode,
            ReportingPermissions.DashboardView,
            ReportingPermissions.DashboardViewCost);
        var client = Authorized(factory, seeded.Token);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await SeedCostEntryAsync(seeded.TenantId, seeded.ProjectId, "committed", "commitment", 100m, today.AddDays(-10));
        await SeedCostEntryAsync(seeded.TenantId, seeded.ProjectId, "committed", "commitment", 50m, today.AddDays(-1));
        await SeedCostEntryAsync(seeded.TenantId, seeded.ProjectId, "paid", "payment", 40m, today.AddDays(-20));
        await SeedCostEntryAsync(seeded.TenantId, seeded.ProjectId, "accrued", "accrual", 999m, today);

        await SeedApprovalAsync(
            seeded.TenantId, seeded.ProjectId, "pending",
            new DateTimeOffset(today.AddDays(-2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), null);
        await SeedApprovalAsync(
            seeded.TenantId, seeded.ProjectId, "approved",
            new DateTimeOffset(today.AddDays(-30).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            new DateTimeOffset(today.AddDays(-20).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

        var response = await client.GetAsync(
            $"/api/v1/reporting/projects/{seeded.ProjectId}/kpi-trends?weeks=3");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"kpi-trends: {(int)response.StatusCode} {body}");

        var trends = await response.Content.ReadFromJsonAsync<KpiTrendsDto>();
        Assert.NotNull(trends);
        Assert.Equal(seeded.ProjectId, trends.ProjectId);
        Assert.Equal(
            [today.AddDays(-14), today.AddDays(-7), today],
            trends.AsOfDates);
        Assert.Equal([0m, 100m, 150m], trends.Series.Committed);
        Assert.Equal([40m, 40m, 40m], trends.Series.Paid);
        Assert.Equal([0, 0, 1], trends.Series.Approvals);
    }

    [DockerFact]
    public async Task HidesMoneySeries_WithoutViewCostPermission()
    {
        await using var factory = CreateFactory();
        // superintendent holds reporting.dashboard.view but not reporting.dashboard.view_cost.
        var seeded = await fixture.SeedTenantAsync(
            factory.Services,
            "superintendent",
            ReportingPermissions.DashboardView);
        await ReportingPostgresFixture.AddProjectMemberAsync(
            factory.Services, seeded.TenantId, seeded.ProjectId, seeded.UserId, seeded.UserId);
        var client = Authorized(factory, seeded.Token);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await SeedCostEntryAsync(seeded.TenantId, seeded.ProjectId, "committed", "commitment", 250m, today);
        await SeedApprovalAsync(
            seeded.TenantId, seeded.ProjectId, "pending",
            new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), null);

        var response = await client.GetAsync(
            $"/api/v1/reporting/projects/{seeded.ProjectId}/kpi-trends");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"kpi-trends: {(int)response.StatusCode} {body}");

        var trends = await response.Content.ReadFromJsonAsync<KpiTrendsDto>();
        Assert.NotNull(trends);
        Assert.Equal(8, trends.AsOfDates.Count);
        Assert.Empty(trends.Series.Committed);
        Assert.Empty(trends.Series.Paid);
        Assert.DoesNotContain("250", body, StringComparison.Ordinal);
        Assert.Equal(1, trends.Series.Approvals[^1]);
    }

    private static HttpClient Authorized(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task SeedCostEntryAsync(
        Guid tenantId, Guid projectId, string measure, string entryKind,
        decimal amount, DateOnly postingDate)
    {
        var entryId = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await SetTenantAsync(connection, tenantId);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO cost.cost_entries
                (id, tenant_id, project_id, cost_category, measure, entry_kind, amount, currency,
                 fx_rate, amount_base, vat_amount_base, posting_date, is_late_posting, period_id,
                 source_type, source_id, source_version, posting_key, created_at)
            VALUES
                (@id, @tenantId, @projectId, 'unclassified', @measure, @entryKind, @amount, 'SAR',
                 1, @amount, 0, @postingDate, false, @periodId,
                 'test', @sourceId, 1, @postingKey, now());
            """;
        command.Parameters.AddWithValue("id", entryId);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("projectId", projectId);
        command.Parameters.AddWithValue("measure", measure);
        command.Parameters.AddWithValue("entryKind", entryKind);
        command.Parameters.AddWithValue("amount", amount);
        command.Parameters.AddWithValue("postingDate", postingDate);
        command.Parameters.AddWithValue("periodId", Guid.CreateVersion7());
        command.Parameters.AddWithValue("sourceId", Guid.CreateVersion7());
        command.Parameters.AddWithValue("postingKey", "test:" + entryId.ToString("N"));
        await command.ExecuteNonQueryAsync();
    }

    private async Task SeedApprovalAsync(
        Guid tenantId, Guid projectId, string status,
        DateTimeOffset requestedAt, DateTimeOffset? decidedAt)
    {
        var instanceId = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await SetTenantAsync(connection, tenantId);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.approval_instances
                (id, tenant_id, record_type, record_id, project_id, requester_id, requested_at,
                 status, policy_id, policy_code, policy_version, amount, currency, context,
                 row_version, decided_at, decided_by)
            VALUES
                (@id, @tenantId, 'cost_budget', @recordId, @projectId, @requesterId, @requestedAt,
                 @status, NULL, 'test-policy', 1, 100, 'SAR', NULL,
                 1, @decidedAt, @decidedBy);
            """;
        command.Parameters.AddWithValue("id", instanceId);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("recordId", Guid.CreateVersion7());
        command.Parameters.AddWithValue("projectId", projectId);
        command.Parameters.AddWithValue("requesterId", Guid.CreateVersion7());
        command.Parameters.AddWithValue("requestedAt", requestedAt);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("decidedAt", (object?)decidedAt ?? DBNull.Value);
        command.Parameters.AddWithValue("decidedBy", decidedAt is null ? DBNull.Value : Guid.CreateVersion7());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var setTenant = connection.CreateCommand();
        setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
        setTenant.Parameters.AddWithValue("tenantId", tenantId.ToString());
        await setTenant.ExecuteNonQueryAsync();
    }
}
