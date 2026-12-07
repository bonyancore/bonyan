using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// COR-109 over real HTTP and PostgreSQL (migration AddTradesAndSetup, RLS on): trade library, template
/// apply and its idempotency, setup steps, readiness and the activation override.
/// The trades and templates are test data: the real library is seeded by GLD-201.
/// </summary>
public sealed class TradeTemplateEndToEndHttpTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly string[] Permissions =
    [
        CorePermissions.ProjectCreate, CorePermissions.ProjectView, CorePermissions.ProjectManage,
        CorePermissions.WorkPackageView, CorePermissions.WorkPackageManage, CorePermissions.PartyCreate,
        CorePermissions.TradeView, CorePermissions.TemplateApply,
    ];

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    ["Core:Parties:BankAccountFingerprintKey"] = "integration-test-fingerprint-key-0123456789abcdef",
                    ["Core:Parties:RequireReview"] = "false",
                }));
        });

    private sealed record Actor(Guid TenantId, Guid UserId, HttpClient Client);

    private static async Task<Actor> NewActorAsync(WebApplicationFactory<Program> factory, params string[] permissions)
    {
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, permissions);
        return new Actor(tenantId, userId, Authorized(factory, token));
    }

    private static HttpClient Authorized(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<ProjectSummary> CreateProjectAsync(
        WebApplicationFactory<Program> factory, Actor actor, bool withClient = true)
    {
        Guid? clientPartyId = null;
        if (withClient)
        {
            var party = await actor.Client.PostAsJsonAsync(
                "/api/v1/core/parties", new CreatePartyRequest("company", "EG", NameEn: $"Client {Guid.NewGuid():N}"));
            Assert.Equal(HttpStatusCode.Created, party.StatusCode);
            clientPartyId = (await party.Content.ReadFromJsonAsync<PartySummary>())!.Id;
        }

        var response = await actor.Client.PostAsJsonAsync("/api/v1/core/projects", new CreateProjectRequest(
            "مشروع القوالب", "residential", "EGP", ClientPartyId: clientPartyId,
            PlannedStartDate: DateOnly.FromDateTime(DateTime.UtcNow.Date),
            PlannedEndDate: DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(365))));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var project = (await response.Content.ReadFromJsonAsync<ProjectSummary>())!;
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, actor.TenantId, project.Id, actor.UserId);
        return project;
    }

    private static async Task InTenantAsync(
        WebApplicationFactory<Program> factory, Guid tenantId, Func<CoreDbContext, TenantId, Task> work)
    {
        var tenant = TenantId.From(tenantId);
        using var scope = factory.Services.CreateScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantSetter>().BeginScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        await work(db, tenant);
    }

    private sealed record Library(Guid TemplateId, List<Guid> TradeIds, Guid OptionalTradeId);

    /// <summary>A template with the given number of per-building and project-wide trades, plus one optional trade.</summary>
    private static async Task<Library> SeedLibraryAsync(
        WebApplicationFactory<Program> factory, Guid tenantId, int perBuilding, int projectWide)
    {
        var tradeIds = new List<Guid>();
        var optionalId = Guid.NewGuid();
        var templateId = Guid.NewGuid();

        await InTenantAsync(factory, tenantId, async (db, tenant) =>
        {
            db.Units.Add(Unit.Create(Guid.NewGuid(), tenant, "m3", "متر مكعب", "Cubic metre", "volume", 1));
            await db.SaveChangesAsync();

            db.TradeTemplates.Add(TradeTemplate.Create(
                templateId, tenant, "RES", "سكني", "Residential", ProjectType.Residential, isSystem: true));

            for (var i = 0; i < perBuilding + projectWide; i++)
            {
                var trade = Trade.Create(
                    Guid.NewGuid(), tenant, $"T{i:D2}", $"عمل {i}", $"Trade {i}", "m3", ProgressMethod.Quantity, i);
                tradeIds.Add(trade.Id);
                db.Trades.Add(trade);
                db.TradeTemplateItems.Add(TradeTemplateItem.Create(
                    Guid.NewGuid(), tenant, templateId, trade.Id,
                    i < perBuilding ? TemplateItemScope.PerBuilding : TemplateItemScope.Project, i));
            }

            db.Trades.Add(Trade.Create(
                optionalId, tenant, "OPT", "اختياري", "Optional", "m3", ProgressMethod.Milestone, 99, isOptional: true));
            db.TradeTemplateItems.Add(TradeTemplateItem.Create(
                Guid.NewGuid(), tenant, templateId, optionalId, TemplateItemScope.Project, 99));

            await db.SaveChangesAsync();
        });

        return new Library(templateId, tradeIds, optionalId);
    }

    private static async Task<List<Guid>> SeedBuildingsAsync(
        WebApplicationFactory<Program> factory, Guid tenantId, Guid projectId, int count)
    {
        var ids = new List<Guid>();
        await InTenantAsync(factory, tenantId, async (db, tenant) =>
        {
            for (var i = 1; i <= count; i++)
            {
                var zone = ProjectZone.Create(
                    Guid.NewGuid(), tenant, projectId, $"B{i}", $"مبنى {i}", ZoneType.Building,
                    path: $"/B{i}", depth: 1, sortOrder: i, nameEn: $"Building {i}");
                ids.Add(zone.Id);
                db.Zones.Add(zone);
            }

            await db.SaveChangesAsync();
        });
        return ids;
    }

    private static async Task<ApplyTemplateResult> ApplyAsync(Actor actor, Guid projectId, ApplyTemplateRequest request)
    {
        var response = await actor.Client.PostAsJsonAsync($"/api/v1/core/projects/{projectId}/apply-template", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ApplyTemplateResult>())!;
    }

    private static async Task<HttpResponseMessage> ActivateAsync(Actor actor, Guid projectId, ActivateProjectRequest body)
    {
        var url = $"/api/v1/core/projects/{projectId}";
        var etag = (await actor.Client.GetAsync(url)).Headers.ETag!.Tag;
        var request = new HttpRequestMessage(HttpMethod.Post, url + "/activate") { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await actor.Client.SendAsync(request);
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private async Task<long> ScalarAsync(string sql, Guid tenantId, Guid projectId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("p", projectId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    [DockerFact]
    public async Task Apply_SixBuildings_Creates88WorkPackages_AndApplyingAgainCreatesNothing()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        // 13 trades per building x 6 buildings + 10 project-wide trades = 88.
        var library = await SeedLibraryAsync(factory, actor.TenantId, perBuilding: 13, projectWide: 10);
        var project = await CreateProjectAsync(factory, actor);
        await SeedBuildingsAsync(factory, actor.TenantId, project.Id, 6);

        var first = await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(library.TemplateId));
        var second = await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(library.TemplateId));

        Assert.Equal((88, 0), (first.CreatedWpCount, first.SkippedWpCount));
        Assert.Equal((0, 88), (second.CreatedWpCount, second.SkippedWpCount));

        Assert.Equal(88, await ScalarAsync(
            "SELECT COUNT(DISTINCT code) FROM core.work_packages WHERE tenant_id=@t AND project_id=@p", actor.TenantId, project.Id));
        Assert.Equal(88, await ScalarAsync(
            "SELECT COUNT(*) FROM platform.outbox WHERE tenant_id=@t AND project_id=@p AND type='core.work_package.created.v1'", actor.TenantId, project.Id));
        Assert.Equal(2, await ScalarAsync(
            "SELECT COUNT(*) FROM core.project_applied_templates WHERE tenant_id=@t AND project_id=@p", actor.TenantId, project.Id));

        var steps = (await actor.Client.GetFromJsonAsync<List<SetupStepSummary>>(
            $"/api/v1/core/projects/{project.Id}/setup-steps"))!;
        Assert.Equal(SetupSteps.All, steps.Select(s => s.StepKey));
        Assert.Equal("complete", steps.Single(s => s.StepKey == "template").Status);
        Assert.All(steps.Where(s => s.StepKey != "template"), s => Assert.Equal("not_started", s.Status));

        var detail = (await actor.Client.GetFromJsonAsync<ProjectDetail>($"/api/v1/core/projects/{project.Id}"))!;
        Assert.Equal(library.TemplateId, detail.TradeTemplateId);
    }

    [DockerFact]
    public async Task Apply_HonoursZoneTradeAndOptionalFilters_AndRejectsBadInput()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        var library = await SeedLibraryAsync(factory, actor.TenantId, perBuilding: 2, projectWide: 1);
        var project = await CreateProjectAsync(factory, actor);
        var buildings = await SeedBuildingsAsync(factory, actor.TenantId, project.Id, 3);

        var oneBuilding = await ApplyAsync(actor, project.Id,
            new ApplyTemplateRequest(library.TemplateId, ZoneIds: [buildings[0]]));
        Assert.Equal(3, oneBuilding.CreatedWpCount); // 2 per building x 1 + 1 project-wide, no optional

        var withOptional = await ApplyAsync(actor, project.Id,
            new ApplyTemplateRequest(library.TemplateId, ZoneIds: [buildings[0]], IncludeOptionalTrades: true));
        Assert.Equal((1, 3), (withOptional.CreatedWpCount, withOptional.SkippedWpCount));

        var oneTrade = await ApplyAsync(actor, project.Id,
            new ApplyTemplateRequest(library.TemplateId, TradeIds: [library.TradeIds[0]]));
        Assert.Equal((2, 1), (oneTrade.CreatedWpCount, oneTrade.SkippedWpCount));

        var url = $"/api/v1/core/projects/{project.Id}/apply-template";
        var foreignZone = await actor.Client.PostAsJsonAsync(
            url, new ApplyTemplateRequest(library.TemplateId, ZoneIds: [Guid.NewGuid()]));
        Assert.Equal(CoreErrorCodes.TemplateZoneInvalid, await ErrorCodeAsync(foreignZone));

        var unknownTemplate = await actor.Client.PostAsJsonAsync(url, new ApplyTemplateRequest(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NotFound, unknownTemplate.StatusCode);
    }

    [DockerFact]
    public async Task Apply_OnCancelledProject_FailsWithProjectClosed_AndNeedsThePermission()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        var library = await SeedLibraryAsync(factory, actor.TenantId, perBuilding: 0, projectWide: 1);
        var project = await CreateProjectAsync(factory, actor);
        var url = $"/api/v1/core/projects/{project.Id}";

        var (viewerId, viewerToken) = await CoreEndToEndHttpTests.SeedSecondUserAsync(
            factory.Services, actor.TenantId, CorePermissions.ProjectView);
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, actor.TenantId, project.Id, viewerId);
        var forbidden = await Authorized(factory, viewerToken)
            .PostAsJsonAsync(url + "/apply-template", new ApplyTemplateRequest(library.TemplateId));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        await InTenantAsync(factory, actor.TenantId, async (db, _) =>
        {
            (await db.Projects.SingleAsync(p => p.Id == project.Id)).Cancel();
            await db.SaveChangesAsync();
        });

        var cancelled = await actor.Client.PostAsJsonAsync(
            url + "/apply-template", new ApplyTemplateRequest(library.TemplateId));
        Assert.Equal(CoreErrorCodes.ProjectClosed, await ErrorCodeAsync(cancelled));
    }

    [DockerFact]
    public async Task Readiness_ReportsBlockers_AndAllPassOnceTheProjectIsComplete()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        var library = await SeedLibraryAsync(factory, actor.TenantId, perBuilding: 0, projectWide: 1);

        var bare = await CreateProjectAsync(factory, actor, withClient: false);
        var missing = (await actor.Client.GetFromJsonAsync<ReadinessSummary>(
            $"/api/v1/core/projects/{bare.Id}/readiness"))!;
        Assert.False(missing.CanActivate);
        var clientCheck = missing.Checks.Single(c => c.CheckKey == "core.client_set");
        Assert.Equal(("fail", true), (clientCheck.Result, clientCheck.IsBlocker));

        var project = await CreateProjectAsync(factory, actor);
        await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(library.TemplateId));
        var url = $"/api/v1/core/projects/{project.Id}/readiness";
        var ready = (await actor.Client.GetFromJsonAsync<ReadinessSummary>(url))!;
        await actor.Client.GetFromJsonAsync<ReadinessSummary>(url); // second call updates the cache in place

        Assert.True(ready.CanActivate);
        Assert.All(ready.Checks, c => Assert.Equal("pass", c.Result));
        Assert.Equal(3, await ScalarAsync(
            "SELECT COUNT(*) FROM core.project_readiness_checks WHERE tenant_id=@t AND project_id=@p", actor.TenantId, project.Id));

        var activated = await ActivateAsync(actor, project.Id, new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.UtcNow)));
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
    }

    [DockerFact]
    public async Task Activate_WithBlockers_NeedsTheOverridePermissionAndAReason()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, Permissions);
        var project = await CreateProjectAsync(factory, actor); // no work packages -> one blocker
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var blocked = await ActivateAsync(actor, project.Id, new ActivateProjectRequest(today));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
        Assert.Equal(CoreErrorCodes.ProjectNotReady, await ErrorCodeAsync(blocked));

        var notAllowed = await ActivateAsync(actor, project.Id,
            new ActivateProjectRequest(today, "please", BlockerOverride: true));
        Assert.Equal(HttpStatusCode.Forbidden, notAllowed.StatusCode);

        var (adminId, adminToken) = await CoreEndToEndHttpTests.SeedSecondUserAsync(
            factory.Services, actor.TenantId,
            CorePermissions.ProjectView, CorePermissions.ProjectManage, CorePermissions.ProjectActivateOverride);
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, actor.TenantId, project.Id, adminId);
        var admin = new Actor(actor.TenantId, adminId, Authorized(factory, adminToken));

        var overridden = await ActivateAsync(admin, project.Id,
            new ActivateProjectRequest(today, "owner approved early start", BlockerOverride: true));
        Assert.True(overridden.IsSuccessStatusCode, await overridden.Content.ReadAsStringAsync());

        Assert.Equal(1, await ScalarAsync(
            "SELECT COUNT(*) FROM core.projects WHERE tenant_id=@t AND id=@p AND status='active' AND go_live_override_reason='owner approved early start'",
            actor.TenantId, project.Id));
        Assert.Equal(1, await ScalarAsync(
            "SELECT COUNT(*) FROM platform.outbox WHERE tenant_id=@t AND project_id=@p AND type='core.project.activated.v1' AND payload->>'goLiveOverridden'='true'",
            actor.TenantId, project.Id));
    }

    [DockerFact]
    public async Task Library_IsListedPerTenant_AndAnotherTenantSeesNothing()
    {
        await using var factory = CreateFactory();
        var owner = await NewActorAsync(factory, Permissions);
        var other = await NewActorAsync(factory, Permissions);
        var library = await SeedLibraryAsync(factory, owner.TenantId, perBuilding: 1, projectWide: 1);

        var trades = (await owner.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades?isActive=true"))!;
        Assert.Equal(3, trades.Count);
        var templates = (await owner.Client.GetFromJsonAsync<List<TemplateSummary>>(
            "/api/v1/core/trade-templates?projectType=residential"))!;
        Assert.Equal("RES", Assert.Single(templates).Code);
        var detail = (await owner.Client.GetFromJsonAsync<TemplateDetail>(
            $"/api/v1/core/trade-templates/{library.TemplateId}"))!;
        Assert.Equal(3, detail.Items.Count);

        Assert.Empty((await other.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades"))!);
        Assert.Empty((await other.Client.GetFromJsonAsync<List<TemplateSummary>>("/api/v1/core/trade-templates"))!);
        var hidden = await other.Client.GetAsync($"/api/v1/core/trade-templates/{library.TemplateId}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        // RLS is forced on all six new tables.
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'core' AND c.relrowsecurity AND c.relforcerowsecurity
              AND c.relname IN ('trades','trade_templates','trade_template_items',
                                'project_applied_templates','project_setup_steps','project_readiness_checks')
            """;
        Assert.Equal(6L, (long)(await cmd.ExecuteScalarAsync())!);
    }
}
