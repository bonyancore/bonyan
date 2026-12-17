using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// COR-109 over real HTTP and PostgreSQL (RLS on): seeding, template apply and its idempotency, setup
/// steps, readiness and the activation override. Some tests use a small made-up library to keep counts short.
/// </summary>
public sealed class TradeTemplateEndToEndHttpTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly string[] Permissions =
    [
        CorePermissions.ProjectCreate, CorePermissions.ProjectView, CorePermissions.ProjectManage,
        CorePermissions.WorkPackageView, CorePermissions.WorkPackageManage, CorePermissions.PartyCreate,
        CorePermissions.TradeView, CorePermissions.TemplateView, CorePermissions.TemplateApply,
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
                "/api/v1/core/parties", new CreatePartyRequest("company", "EG", NameEn: $"Client {Guid.NewGuid():N}", Roles: ["client"]));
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
                Guid.NewGuid(), tenant, templateId, optionalId, TemplateItemScope.Project, 99, includeByDefault: false));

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

    private static async Task<ReadinessSummary> EvaluateAsync(Actor actor, Guid projectId)
    {
        var response = await actor.Client.PostAsync($"/api/v1/core/projects/{projectId}/readiness:evaluate", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReadinessSummary>())!;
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
    public async Task Seed_ThenApplyResidentialToSixBuildings_Creates88_WithCodesAndCostCodes()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory, [.. Permissions, CorePermissions.SeedRun]);

        var seeded = await SeedAsync(actor);
        Assert.Equal(["units", "trades", "cost_codes", "trade_templates"], seeded.Select(r => r.SeedName));
        // The trades step also seeds the default activities of each trade (Spec 02 §4.3.2).
        Assert.Equal(22 + SeedCatalog.TradeActivities.Values.Sum(a => a.Count), seeded[1].Inserted);

        // BR-COR-30: a second run adds nothing, and leaves a customised row alone.
        await InTenantAsync(factory, actor.TenantId, async (db, _) =>
        {
            var leaf = await db.CostCodes.SingleAsync(c => c.Code == "07.M.010");
            Assert.Equal("07.M.010", leaf.Path);
            Assert.False(await db.CostCodes.AnyAsync(c => c.Path != c.Code));
            leaf.Rename("اسم العميل", "Tenant name");
            await db.SaveChangesAsync();
        });
        var again = await SeedAsync(actor);
        Assert.All(again, r => Assert.Equal((0, 0), (r.Inserted, r.Updated)));
        Assert.Equal(1, again.Single(r => r.SeedName == "cost_codes").SkippedCustomized);

        var templates = (await actor.Client.GetFromJsonAsync<List<TemplateSummary>>("/api/v1/core/trade-templates"))!;
        var residential = templates.Single(t => t.Code == "RES").Id;

        var project = await CreateProjectAsync(factory, actor);
        await SeedBuildingsAsync(factory, actor.TenantId, project.Id, 6);

        var first = await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(residential));
        var second = await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(residential));

        Assert.Equal((88, 0), (first.Created, first.Skipped));
        Assert.Equal((0, 88), (second.Created, second.Skipped));
        Assert.Empty(first.Warnings);
        Assert.NotEqual(first.ApplyRunId, second.ApplyRunId);

        Assert.Equal(88, await ScalarAsync(
            "SELECT COUNT(DISTINCT code) FROM core.work_packages WHERE tenant_id=@t AND project_id=@p", actor.TenantId, project.Id));
        Assert.Equal(1, await ScalarAsync(
            "SELECT COUNT(*) FROM core.work_packages WHERE tenant_id=@t AND project_id=@p AND code='B1-07' AND template_item_id IS NOT NULL", actor.TenantId, project.Id));
        Assert.Equal(1, await ScalarAsync(
            "SELECT COUNT(*) FROM core.work_packages WHERE tenant_id=@t AND project_id=@p AND code='19' AND is_time_related", actor.TenantId, project.Id));
        // Trade 07 has six listed leaves plus the generic O.010.
        Assert.Equal(7, await ScalarAsync(
            """
            SELECT COUNT(*) FROM core.work_package_cost_codes l JOIN core.work_packages w ON w.id = l.work_package_id
            WHERE w.tenant_id=@t AND w.project_id=@p AND w.code='B1-07'
            """, actor.TenantId, project.Id));
        Assert.Equal(88, await ScalarAsync(
            "SELECT COUNT(*) FROM platform.outbox WHERE tenant_id=@t AND project_id=@p AND type='core.work_package.created.v1' AND jsonb_array_length(payload->'costCodeIds') > 0", actor.TenantId, project.Id));
        Assert.Equal(2, await ScalarAsync(
            "SELECT COUNT(*) FROM core.project_applied_templates WHERE tenant_id=@t AND project_id=@p", actor.TenantId, project.Id));

        // Archived work packages are not brought back.
        await InTenantAsync(factory, actor.TenantId, async (db, _) =>
        {
            (await db.WorkPackages.SingleAsync(w => w.ProjectId == project.Id && w.Code == "B2-05")).Archive();
            await db.SaveChangesAsync();
        });
        var third = await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(residential));
        Assert.Equal((0, 88), (third.Created, third.Skipped));

        var steps = (await actor.Client.GetFromJsonAsync<List<SetupStepSummary>>(
            $"/api/v1/core/projects/{project.Id}/setup-steps"))!;
        Assert.Equal(SetupSteps.All, steps.Select(s => s.StepKey));
        Assert.Equal("complete", steps.Single(s => s.StepKey == "template").Status);

        var detail = (await actor.Client.GetFromJsonAsync<ProjectDetail>($"/api/v1/core/projects/{project.Id}"))!;
        Assert.Equal(residential, detail.TradeTemplateId);

        // Manual creation of a library trade follows the same code rule.
        var elevators = (await actor.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades"))!
            .Single(t => t.Code == "16");
        var manual = await actor.Client.PostAsJsonAsync("/api/v1/core/work-packages", new CreateWorkPackageRequest(
            project.Id, elevators.Id, "مصاعد", "Lifts", "stage", false));
        Assert.True(manual.IsSuccessStatusCode, await manual.Content.ReadAsStringAsync());
        Assert.Equal("16", (await manual.Content.ReadFromJsonAsync<WorkPackageSummary>())!.Code);
    }

    [DockerFact]
    public async Task CostCodeLinks_Validate_DisabledTrade_SetupSteps_AndPartyScopes()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(factory,
        [
            .. Permissions, CorePermissions.SeedRun, CorePermissions.CostCodeView, CorePermissions.CostCodeManage,
            CorePermissions.PartyView, CorePermissions.PartyManage,
        ]);
        await SeedAsync(actor);
        var project = await CreateProjectAsync(factory, actor);
        var trade = (await actor.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades"))!
            .Single(t => t.Code == "07");
        var codes = (await actor.Client.GetFromJsonAsync<List<CostCodeSummary>>("/api/v1/core/cost-codes/tree"))!;
        var leaves = codes.Where(c => c.IsPostable && c.TradeId == trade.Id).Take(2).ToList();
        var foreign = codes.First(c => c.IsPostable && c.TradeId != trade.Id);

        var created = await actor.Client.PostAsJsonAsync("/api/v1/core/work-packages", new CreateWorkPackageRequest(
            project.Id, trade.Id, "عزل", "Waterproofing", "stage", false));
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var workPackage = (await created.Content.ReadFromJsonAsync<WorkPackageSummary>())!;

        async Task<WorkPackageValidation> Validate(Guid costCodeId) =>
            (await actor.Client.GetFromJsonAsync<WorkPackageValidation>(
                $"/api/v1/core/work-packages/validate?projectId={project.Id}&workPackageId={workPackage.Id}&costCodeId={costCodeId}"))!;

        // No links yet: a code of the same trade passes with a warning, another trade's does not.
        Assert.Equal(new WorkPackageValidation(true, CoreErrorCodes.WorkPackageNoCostCodes), await Validate(leaves[0].Id));
        Assert.False((await Validate(foreign.Id)).Valid);

        var linksUrl = $"/api/v1/core/work-packages/{workPackage.Id}/cost-codes";
        var rejected = await actor.Client.PutAsJsonAsync(linksUrl, new SetWorkPackageCostCodesRequest([foreign.Id]));
        Assert.Equal(CoreErrorCodes.CostCodeNotAllowedForWorkPackage, await ErrorCodeAsync(rejected));
        var linked = await actor.Client.PutAsJsonAsync(
            linksUrl, new SetWorkPackageCostCodesRequest([leaves[0].Id], leaves[0].Id));
        Assert.True(linked.IsSuccessStatusCode, await linked.Content.ReadAsStringAsync());
        Assert.Equal(new WorkPackageValidation(true), await Validate(leaves[0].Id));
        Assert.False((await Validate(leaves[1].Id)).Valid);

        // BR-COR-31: deactivating a code unlinks it from planned work packages.
        var deactivated = await actor.Client.PostAsync($"/api/v1/core/cost-codes/{leaves[0].Id}/deactivate", null);
        Assert.True(deactivated.IsSuccessStatusCode, await deactivated.Content.ReadAsStringAsync());
        await InTenantAsync(factory, actor.TenantId, async (db, _) =>
        {
            Assert.False(await db.WorkPackageCostCodes.AnyAsync(l => l.WorkPackageId == workPackage.Id));
            var row = await db.Trades.SingleAsync(t => t.Id == trade.Id);
            db.Entry(row).Property(t => t.IsEnabled).CurrentValue = false;
            await db.SaveChangesAsync();
        });

        var disabled = await actor.Client.PostAsJsonAsync("/api/v1/core/work-packages", new CreateWorkPackageRequest(
            project.Id, trade.Id, "عزل ٢", "Waterproofing 2", "stage", false));
        Assert.Equal(CoreErrorCodes.TradeDisabled, await ErrorCodeAsync(disabled));

        var setup = $"/api/v1/core/projects/{project.Id}/setup";
        var early = await actor.Client.PostAsync($"{setup}/review/complete", null);
        Assert.Equal(CoreErrorCodes.SetupStepBlocked, await ErrorCodeAsync(early));
        Assert.True((await actor.Client.PostAsync($"{setup}/details/complete", null)).IsSuccessStatusCode);
        Assert.True((await actor.Client.PostAsync($"{setup}/review/complete", null)).IsSuccessStatusCode);
        var unskippable = await actor.Client.PostAsJsonAsync($"{setup}/team/skip", new SkipSetupStepRequest("later"));
        Assert.Equal(CoreErrorCodes.SetupStepNotSkippable, await ErrorCodeAsync(unskippable));
        Assert.True((await actor.Client.PostAsJsonAsync(
            $"{setup}/schedule/skip", new SkipSetupStepRequest("no schedule yet"))).IsSuccessStatusCode);
        Assert.True((await actor.Client.PostAsync($"{setup}/details/reopen", null)).IsSuccessStatusCode);
        var steps = (await actor.Client.GetFromJsonAsync<List<SetupStepSummary>>(setup))!;
        Assert.Equal("in_progress", steps.Single(s => s.StepKey == "review").Status);
        Assert.Equal("skipped", steps.Single(s => s.StepKey == "schedule").Status);

        var party = await actor.Client.PostAsJsonAsync(
            "/api/v1/core/parties", new CreatePartyRequest("company", "EG", NameEn: $"Sub {Guid.NewGuid():N}"));
        var partyId = (await party.Content.ReadFromJsonAsync<PartySummary>())!.Id;
        var scopesUrl = $"/api/v1/core/parties/{partyId}/scopes";
        Assert.True((await actor.Client.PutAsJsonAsync(
            scopesUrl, new SetPartyTradeScopesRequest([trade.Id]))).IsSuccessStatusCode);
        var scopes = (await actor.Client.GetFromJsonAsync<PartyScopesResponse>(scopesUrl))!;
        Assert.Equal([trade.Id], scopes.TradeIds);
    }

    [DockerFact]
    public async Task Seed_UnknownNameIsRejected_AndNeedsThePermission()
    {
        await using var factory = CreateFactory();
        var admin = await NewActorAsync(factory, CorePermissions.SeedRun);
        var viewer = await NewActorAsync(factory, Permissions);

        var unknown = await admin.Client.PostAsJsonAsync("/api/v1/core/seed:run", new RunSeedRequest("materials"));
        Assert.Equal(CoreErrorCodes.SeedNameUnknown, await ErrorCodeAsync(unknown));

        var forbidden = await viewer.Client.PostAsJsonAsync("/api/v1/core/seed:run", new RunSeedRequest());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private static async Task<List<SeedRunResult>> SeedAsync(Actor actor)
    {
        var response = await actor.Client.PostAsJsonAsync("/api/v1/core/seed:run", new RunSeedRequest());
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<List<SeedRunResult>>())!;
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
            new ApplyTemplateRequest(library.TemplateId, new ApplyTemplateOptions(ZoneIds: [buildings[0]])));
        Assert.Equal(3, oneBuilding.Created); // 2 per building x 1 + 1 project-wide, no optional

        var withOptional = await ApplyAsync(actor, project.Id,
            new ApplyTemplateRequest(
                library.TemplateId, new ApplyTemplateOptions(IncludeOptionalTrades: true, ZoneIds: [buildings[0]])));
        Assert.Equal((1, 3), (withOptional.Created, withOptional.Skipped));

        var oneTrade = await ApplyAsync(actor, project.Id,
            new ApplyTemplateRequest(library.TemplateId, new ApplyTemplateOptions(TradeIds: [library.TradeIds[0]])));
        Assert.Equal((2, 1), (oneTrade.Created, oneTrade.Skipped));

        var url = $"/api/v1/core/projects/{project.Id}/apply-template";
        var foreignZone = await actor.Client.PostAsJsonAsync(
            url, new ApplyTemplateRequest(library.TemplateId, new ApplyTemplateOptions(ZoneIds: [Guid.NewGuid()])));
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
        var url = $"/api/v1/core/projects/{project.Id}/readiness";
        var before = await EvaluateAsync(actor, project.Id);
        Assert.Equal("fail", before.Checks.Single(c => c.CheckKey == "core.work_packages_exist").Result);

        await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(library.TemplateId));
        var cached = (await actor.Client.GetFromJsonAsync<ReadinessSummary>(url))!;
        Assert.False(cached.CanActivate); // GET returns what was last evaluated
        var ready = await EvaluateAsync(actor, project.Id);

        Assert.True(ready.CanActivate);
        Assert.Equal(
            ["core.client_set:pass", "core.dates_set:pass", "core.fiscal_period_covers:not_applicable",
             "core.fx_available:not_applicable", "core.work_packages_exist:pass",
             "core.work_packages_have_cost_codes:fail", "core.zones_exist:fail"],
            ready.Checks.Select(c => $"{c.CheckKey}:{c.Result}"));
        Assert.Equal(7, await ScalarAsync(
            "SELECT COUNT(*) FROM core.project_readiness_checks WHERE tenant_id=@t AND project_id=@p", actor.TenantId, project.Id));
        var steps = (await actor.Client.GetFromJsonAsync<List<SetupStepSummary>>(
            $"/api/v1/core/projects/{project.Id}/setup-steps"))!;
        Assert.Equal("complete", steps.Single(x => x.StepKey == "details").Status);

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
        Assert.Equal(CoreErrorCodes.ReadinessBlockersOpen, await ErrorCodeAsync(blocked));

        var notAllowed = await ActivateAsync(actor, project.Id,
            new ActivateProjectRequest(today, "please let me start", Override: true));
        Assert.Equal(HttpStatusCode.Forbidden, notAllowed.StatusCode);

        var (adminId, adminToken) = await CoreEndToEndHttpTests.SeedSecondUserAsync(
            factory.Services, actor.TenantId,
            CorePermissions.ProjectView, CorePermissions.ProjectManage, CorePermissions.ProjectActivateOverride);
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, actor.TenantId, project.Id, adminId);
        var admin = new Actor(actor.TenantId, adminId, Authorized(factory, adminToken));

        var overridden = await ActivateAsync(admin, project.Id,
            new ActivateProjectRequest(today, "owner approved early start", Override: true));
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

        var trades = (await owner.Client.GetFromJsonAsync<List<TradeSummary>>("/api/v1/core/trades?isEnabled=true"))!;
        Assert.Equal(2, trades.Count); // the optional trade starts disabled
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

        // RLS is forced on all the new tables.
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'core' AND c.relrowsecurity AND c.relforcerowsecurity
              AND c.relname IN ('trades','trade_templates','trade_template_items',
                                'project_applied_templates','project_setup_steps','project_readiness_checks',
                                'work_package_cost_codes','seed_runs','party_scopes','party_block_history')
            """;
        Assert.Equal(10L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [DockerFact]
    public async Task DisableTemplate_InUse_IsRejected()
    {
        await using var factory = CreateFactory();
        var actor = await NewActorAsync(
            factory, [.. Permissions, CorePermissions.TemplateManage]);
        var library = await SeedLibraryAsync(factory, actor.TenantId, perBuilding: 1, projectWide: 0);
        var project = await CreateProjectAsync(factory, actor);
        await ApplyAsync(actor, project.Id, new ApplyTemplateRequest(library.TemplateId));

        var detailUrl = $"/api/v1/core/trade-templates/{library.TemplateId}";
        var templates = (await actor.Client.GetFromJsonAsync<List<TemplateSummary>>("/api/v1/core/trade-templates"))!;
        var template = templates.Single(t => t.Id == library.TemplateId);
        var request = new HttpRequestMessage(HttpMethod.Patch, detailUrl)
        {
            Content = JsonContent.Create(
                new UpdateTradeTemplateRequest("سكني", "Residential", "residential", IsActive: false)),
        };
        request.Headers.TryAddWithoutValidation("If-Match", ETagHelper.ToETag(template.RowVersion));

        var response = await actor.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(CoreErrorCodes.TemplateInUse, await ErrorCodeAsync(response));
    }
}
