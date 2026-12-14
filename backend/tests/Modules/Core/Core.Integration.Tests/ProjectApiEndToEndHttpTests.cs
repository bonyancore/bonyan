using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// COR-103 over real HTTP and PostgreSQL: keyset list, PATCH with If-Match, contract-value visibility,
/// lifecycle events in platform.outbox, work package list / edit / archive, tenant isolation.
/// </summary>
public sealed class ProjectApiEndToEndHttpTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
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

    private static HttpClient Auth(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static HttpRequestMessage WithIfMatch(HttpMethod method, string url, string etag, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return request;
    }

    [DockerFact]
    public async Task ProjectMembers_ProxyReturnsThePlatformRows()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.ProjectView, CorePermissions.ProjectCreate, CorePermissions.ProjectManage);
        using var client = Auth(factory, token);
        var project = await CreateProjectAsync(client, "مشروع الأعضاء");
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, project.Id, userId);

        var response = await client.GetAsync($"/api/v1/core/projects/{project.Id}/members");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rows = (await response.Content.ReadFromJsonAsync<List<ProjectMemberDto>>())!;
        var member = Assert.Single(rows);
        Assert.Equal(userId, member.UserId);
        Assert.True(member.IsActive);
    }

    private static async Task<ProjectSummary> CreateProjectAsync(HttpClient client, string nameAr, string type = "commercial")
    {
        var party = await client.PostAsJsonAsync(
            "/api/v1/core/parties", new CreatePartyRequest("company", "EG", NameEn: $"Client {Guid.NewGuid():N}"));
        Assert.Equal(HttpStatusCode.Created, party.StatusCode);
        var clientParty = (await party.Content.ReadFromJsonAsync<PartySummary>())!;

        var response = await client.PostAsJsonAsync(
            "/api/v1/core/projects", new CreateProjectRequest(
                nameAr, type, "EGP", ClientPartyId: clientParty.Id,
                PlannedStartDate: DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(-1)),
                PlannedEndDate: DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(120))));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectSummary>())!;
    }

    private async Task<List<string>> OutboxTypesAsync(Guid tenantId, Guid projectId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT type FROM platform.outbox WHERE tenant_id = @t AND project_id = @p ORDER BY occurred_at, id";
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("p", projectId);
        var types = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            types.Add(reader.GetString(0));
        }

        return types;
    }

    private static readonly string[] AllPermissions =
    [
        CorePermissions.ProjectCreate, CorePermissions.ProjectView, CorePermissions.ProjectManage,
        CorePermissions.ProjectClose, CorePermissions.ProjectReopen,
        CorePermissions.WorkPackageView, CorePermissions.WorkPackageManage, CorePermissions.PartyCreate, CorePermissions.ProjectActivateOverride,
    ];

    [DockerFact]
    public async Task ProjectList_PagesByCursor_FiltersAndNeverLeaksAnotherTenant()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, AllPermissions);
        var (otherTenant, otherUser, otherToken) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, AllPermissions);
        var client = Auth(factory, token);
        var other = Auth(factory, otherToken);

        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var p = await CreateProjectAsync(client, $"مشروع {i}", i % 2 == 0 ? "commercial" : "residential");
            await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, p.Id, userId);
            ids.Add(p.Id);
        }

        var foreign = await CreateProjectAsync(other, "مشروع غريب");
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, otherTenant, foreign.Id, otherUser);

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = "/api/v1/core/projects?limit=2" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
            var page = (await client.GetFromJsonAsync<ProjectPage>(url))!;
            seen.AddRange(page.Items.Select(i => i.Id));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        Assert.Equal(3, pages);
        Assert.Equal(5, seen.Count);
        Assert.Equal(ids.Order(), seen.Order());
        Assert.DoesNotContain(foreign.Id, seen);

        var commercial = (await client.GetFromJsonAsync<ProjectPage>("/api/v1/core/projects?projectType=commercial"))!;
        Assert.Equal(3, commercial.Items.Count);

        var searched = (await client.GetFromJsonAsync<ProjectPage>("/api/v1/core/projects?q=" + Uri.EscapeDataString("مشروع 3")))!;
        Assert.Single(searched.Items);

        var bad = await client.GetAsync("/api/v1/core/projects?status=zombie");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        var badCursor = await client.GetAsync("/api/v1/core/projects?cursor=garbage");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badCursor.StatusCode);
    }

    [DockerFact]
    public async Task ProjectPatch_RequiresIfMatch_UpdatesOnlySentFields_AndHidesContractValueFromViewers()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, AllPermissions);
        var (viewerId, viewerToken) = await CoreEndToEndHttpTests.SeedSecondUserAsync(
            factory.Services, tenantId, CorePermissions.ProjectView);
        var client = Auth(factory, token);
        var viewer = Auth(factory, viewerToken);

        var project = await CreateProjectAsync(client, "برج النيل");
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, project.Id, userId);
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, project.Id, viewerId);
        var url = $"/api/v1/core/projects/{project.Id}";

        var etag = (await client.GetAsync(url)).Headers.ETag!.Tag;

        var noHeader = await client.PatchAsJsonAsync(url, new UpdateProjectRequest(City: "Giza"));
        Assert.Equal(HttpStatusCode.PreconditionRequired, noHeader.StatusCode);

        var stale = await client.SendAsync(WithIfMatch(HttpMethod.Patch, url, "\"999999\"", new UpdateProjectRequest(City: "Giza")));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        var ok = await client.SendAsync(WithIfMatch(HttpMethod.Patch, url, etag, new UpdateProjectRequest(
            City: "Giza", ContractType: "lump_sum", ContractValueAmount: 7_500_000m)));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var updated = (await ok.Content.ReadFromJsonAsync<ProjectDetail>())!;
        Assert.Equal("Giza", updated.City);
        Assert.Equal(7_500_000m, updated.ContractValueAmount);
        Assert.Equal("برج النيل", updated.NameAr);
        Assert.NotEqual(etag, ok.Headers.ETag!.Tag);

        // The first ETag is now stale.
        var replay = await client.SendAsync(WithIfMatch(HttpMethod.Patch, url, etag, new UpdateProjectRequest(City: "Cairo")));
        Assert.Equal(HttpStatusCode.PreconditionFailed, replay.StatusCode);

        var asViewer = (await viewer.GetFromJsonAsync<ProjectDetail>(url))!;
        Assert.Equal("Giza", asViewer.City);
        Assert.Null(asViewer.ContractValueAmount);

        var asManager = (await client.GetFromJsonAsync<ProjectDetail>(url))!;
        Assert.Equal(7_500_000m, asManager.ContractValueAmount);

        var forbidden = await viewer.SendAsync(WithIfMatch(
            HttpMethod.Patch, url, ok.Headers.ETag.Tag, new UpdateProjectRequest(City: "Hacked")));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var invalid = await client.SendAsync(WithIfMatch(
            HttpMethod.Patch, url, ok.Headers.ETag.Tag, new UpdateProjectRequest(ContractType: "barter")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(CoreErrorCodes.ProjectContractTypeInvalid, problem.GetProperty("code").GetString());
    }

    [DockerFact]
    public async Task ProjectLifecycle_WritesAnEventPerStep_ToThePlatformOutbox()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, AllPermissions);
        var client = Auth(factory, token);

        var project = await CreateProjectAsync(client, "مشروع الأحداث");
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, project.Id, userId);
        var url = $"/api/v1/core/projects/{project.Id}";

        async Task<string> Step(string action, object? body = null)
        {
            var etag = (await client.GetAsync(url)).Headers.ETag!.Tag;
            var response = await client.SendAsync(WithIfMatch(HttpMethod.Post, $"{url}/{action}", etag, body));
            Assert.True(response.IsSuccessStatusCode, $"{action}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return response.Headers.ETag!.Tag;
        }

        var workPackage = await client.PostAsJsonAsync("/api/v1/core/work-packages", new CreateWorkPackageRequest(
            project.Id, await TestTrades.AddAsync(factory.Services, tenantId), "بند", "Item", "quantity", false));
        Assert.Equal(HttpStatusCode.Created, workPackage.StatusCode);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await Step("activate", new ActivateProjectRequest(today));
        await Step("hold", new ProjectStateActionRequest("rain"));
        await Step("resume");
        await Step("begin-closing");
        await Step("close", new CloseProjectRequest(today));
        await Step("reopen", new ProjectStateActionRequest("final account dispute"));

        var types = await OutboxTypesAsync(tenantId, project.Id);
        Assert.Equal(
            [
                "core.project.created.v1",
                "core.work_package.created.v1",
                "core.work_package.updated.v1", // activating the project activates it
                "core.project.activated.v1",
                "core.project.status_changed.v1", // hold
                "core.project.status_changed.v1", // resume
                "core.project.status_changed.v1", // begin-closing
                "core.project.closed.v1",
                "core.project.status_changed.v1", // reopen
            ],
            types);
    }

    [DockerFact]
    public async Task WorkPackage_List_Patch_Archive_PublishEvents_AndRejectsDuplicateOrForeignInput()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, AllPermissions);
        var client = Auth(factory, token);

        var project = await CreateProjectAsync(client, "مشروع البنود");
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, project.Id, userId);
        var projectUrl = $"/api/v1/core/projects/{project.Id}";
        var etag = (await client.GetAsync(projectUrl)).Headers.ETag!.Tag;
        var activate = await client.SendAsync(WithIfMatch(
            HttpMethod.Post, $"{projectUrl}/activate", etag,
            new ActivateProjectRequest(
                DateOnly.FromDateTime(DateTime.UtcNow), "work packages follow", Override: true)));
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);

        var created = new List<WorkPackageSummary>();
        for (var i = 0; i < 3; i++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/core/work-packages", new CreateWorkPackageRequest(
                project.Id, await TestTrades.AddAsync(factory.Services, tenantId), $"بند {i}", $"Item {i}", "quantity", false));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            created.Add((await response.Content.ReadFromJsonAsync<WorkPackageSummary>())!);
        }

        // keyset paging by project
        var first = (await client.GetFromJsonAsync<WorkPackagePage>(
            $"/api/v1/core/work-packages?projectId={project.Id}&limit=2"))!;
        var second = (await client.GetFromJsonAsync<WorkPackagePage>(
            $"/api/v1/core/work-packages?projectId={project.Id}&limit=2&cursor={Uri.EscapeDataString(first.NextCursor!)}"))!;
        Assert.Equal(2, first.Items.Count);
        Assert.Single(second.Items);
        Assert.Null(second.NextCursor);
        Assert.Equal(created.Select(c => c.Id).Order(), first.Items.Concat(second.Items).Select(i => i.Id).Order());

        // partial edit with If-Match
        var wp = created[0];
        var wpUrl = $"/api/v1/core/work-packages/{wp.Id}";
        var wpEtag = (await client.GetAsync(wpUrl)).Headers.ETag!.Tag;

        var noHeader = await client.PatchAsJsonAsync(wpUrl, new UpdateWorkPackageRequest(NameEn: "Renamed"));
        Assert.Equal(HttpStatusCode.PreconditionRequired, noHeader.StatusCode);

        var patched = await client.SendAsync(WithIfMatch(
            HttpMethod.Patch, wpUrl, wpEtag, new UpdateWorkPackageRequest(NameEn: "Renamed")));
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var body = (await patched.Content.ReadFromJsonAsync<WorkPackageSummary>())!;
        Assert.Equal("Renamed", body.NameEn);
        Assert.Equal(wp.NameAr, body.NameAr);

        // unknown unit and a zone of nowhere are rejected, not stored
        var badUnit = await client.SendAsync(WithIfMatch(
            HttpMethod.Patch, wpUrl, patched.Headers.ETag!.Tag, new UpdateWorkPackageRequest(DefaultUnitCode: "NOPE-UNIT")));
        Assert.False(badUnit.IsSuccessStatusCode);
        var badZone = await client.PostAsJsonAsync("/api/v1/core/work-packages", new CreateWorkPackageRequest(
            project.Id, Guid.NewGuid(), "بند", "Item", "quantity", false, ZoneId: Guid.NewGuid()));
        Assert.False(badZone.IsSuccessStatusCode);

        // an active work package cannot be archived directly (planned, on_hold or completed only)
        var tooEarly = await client.SendAsync(WithIfMatch(HttpMethod.Post, $"{wpUrl}/archive", patched.Headers.ETag!.Tag));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooEarly.StatusCode);

        var held = await client.SendAsync(WithIfMatch(
            HttpMethod.Post, $"{wpUrl}/hold", patched.Headers.ETag!.Tag, new WorkPackageStateActionRequest("waiting")));
        Assert.Equal(HttpStatusCode.OK, held.StatusCode);
        var archived = await client.SendAsync(WithIfMatch(HttpMethod.Post, $"{wpUrl}/archive", held.Headers.ETag!.Tag));
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        Assert.Equal("archived", (await archived.Content.ReadFromJsonAsync<WorkPackageSummary>())!.Status);

        var types = await OutboxTypesAsync(tenantId, project.Id);
        Assert.Equal(3, types.Count(t => t == "core.work_package.created.v1"));
        // edit + hold + archive: status changes are updates that carry "status" in changedFields
        Assert.Equal(3, types.Count(t => t == "core.work_package.updated.v1"));
        Assert.Equal(1, types.Count(t => t == "core.work_package.archived.v1"));
    }

    [DockerFact]
    public async Task ConcurrentWorkPackageCreates_GetDistinctSequentialCodes()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await CoreEndToEndHttpTests.SeedTenantUserAsync(factory.Services, AllPermissions);
        var client = Auth(factory, token);

        var project = await CreateProjectAsync(client, "مشروع التزامن");
        await CoreEndToEndHttpTests.SeedProjectMemberAsync(factory.Services, tenantId, project.Id, userId);

        var trades = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            trades.Add(await TestTrades.AddAsync(factory.Services, tenantId, $"C{i}"));
        }

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => client.PostAsJsonAsync(
            "/api/v1/core/work-packages",
            new CreateWorkPackageRequest(project.Id, trades[i], $"بند {i}", $"Item {i}", "quantity", false))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var codes = new List<string>();
        foreach (var r in responses)
        {
            codes.Add((await r.Content.ReadFromJsonAsync<WorkPackageSummary>())!.Code);
        }

        Assert.Equal(8, codes.Distinct().Count());
        Assert.Equal(
            Enumerable.Range(0, 8).Select(n => $"C{n}"),
            codes.Order());
    }
}
