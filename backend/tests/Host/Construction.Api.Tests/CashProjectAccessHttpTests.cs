using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Construction.Api.Tests;

/// <summary>
/// CSH-201 API-level proof: every Cash receivable, payable and forecast endpoint enforces
/// project membership via the real ProjectContext, filters list results to visible projects,
/// and denies cross-project reads and writes.
/// </summary>
public sealed class CashProjectAccessHttpTests
{
    private static readonly string[] CashPermissionCodes =
    [
        "cash.receivable.view", "cash.receivable.manage",
        "cash.payable.view", "cash.payable.plan", "cash.payable.propose",
        "cash.forecast.view"
    ];

    [Fact]
    public async Task ReceivableEndpoints_FilterList_AllowMemberProject_AndDenyCrossProject()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;

        // List without projectId filters to projects the user is a member of.
        var listAll = await client.GetAsync("/api/v1/cash/receivables");
        Assert.True(listAll.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)listAll.StatusCode}: {await listAll.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await listAll.Content.ReadAsStringAsync()))
        {
            var items = doc.RootElement.GetProperty("items").EnumerateArray().ToList();
            var item = Assert.Single(items);
            Assert.Equal(env.ProjectA, item.GetProperty("projectId").GetGuid());
            Assert.NotEqual(env.ReceivableB, item.GetProperty("id").GetGuid());
        }

        // Explicit visible project succeeds.
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/receivables?projectId={env.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/receivables/{env.ReceivableA}")).StatusCode);

        // Cross-project list and detail are denied.
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/receivables?projectId={env.ProjectB}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/receivables/{env.ReceivableB}")).StatusCode);

        // Cross-project create and mark-received are denied.
        var deniedSourceId = Guid.NewGuid();
        var createB = await PostWithIdempotencyKeyAsync(client, "/api/v1/cash/receivables", new CreateReceivableRequest(
            env.ProjectB, "payment_cert", deniedSourceId, 1, new DateOnly(2026, 12, 20),
            1000m, "SAR", 80, null));
        Assert.Equal(HttpStatusCode.NotFound, createB.StatusCode);

        var markReceivedB = await client.PatchAsJsonAsync(
            $"/api/v1/cash/receivables/{env.ReceivableB}/mark-received",
            new MarkReceivedRequest(new DateOnly(2026, 12, 15), 950m));
        Assert.Equal(HttpStatusCode.NotFound, markReceivedB.StatusCode);

        // Denied cross-project writes did not insert or mutate project B data.
        using (var scope = env.Factory.Services.CreateScope())
        {
            var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();
            var projectBReceivables = await cashDb.Receivables
                .Where(r => r.ProjectId == env.ProjectB)
                .ToListAsync();
            var unchangedB = Assert.Single(projectBReceivables);
            Assert.Equal(env.ReceivableB, unchangedB.Id);
            Assert.DoesNotContain(projectBReceivables, r => r.SourceId == deniedSourceId);
            Assert.False(unchangedB.Received);
            Assert.Null(unchangedB.ReceivedDate);
            Assert.Null(unchangedB.ReceivedAmountBase);
            Assert.Equal(0, unchangedB.RowVersion);
        }

        // Writes on the member project succeed.
        var createA = await PostWithIdempotencyKeyAsync(client, "/api/v1/cash/receivables", new CreateReceivableRequest(
            env.ProjectA, "payment_cert", Guid.NewGuid(), 1, new DateOnly(2026, 12, 22),
            1200m, "SAR", 85, "api test"));
        Assert.Equal(HttpStatusCode.Created, createA.StatusCode);

        var markReceivedA = await client.PatchAsJsonAsync(
            $"/api/v1/cash/receivables/{env.ReceivableA}/mark-received",
            new MarkReceivedRequest(new DateOnly(2026, 12, 15), 950m));
        Assert.Equal(HttpStatusCode.NoContent, markReceivedA.StatusCode);

        // CSH-201 change signal: project A forecast is marked dirty by the receivable change.
        using var dirtyScope = env.Factory.Services.CreateScope();
        var dirtyDb = dirtyScope.ServiceProvider.GetRequiredService<CashDbContext>();
        var dirty = Assert.Single(await dirtyDb.ForecastDirtyStates
            .Where(d => d.ProjectId == env.ProjectA).ToListAsync());
        Assert.Equal("receivable.received", dirty.Reason);
        Assert.False(await dirtyDb.ForecastDirtyStates.AnyAsync(d => d.ProjectId == env.ProjectB));
    }

    [Fact]
    public async Task CreateReceivable_WithSameIdempotencyKey_ReplaysAndInsertsOnce()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;
        var sourceId = Guid.NewGuid();
        var body = new CreateReceivableRequest(
            env.ProjectA, "payment_cert", sourceId, 1, new DateOnly(2026, 12, 20),
            1000m, "SAR", 80, "idempotent create");
        const string key = "receivable-create-replay-001";

        async Task<HttpResponseMessage> SendAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cash/receivables")
            {
                Content = JsonContent.Create(body)
            };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request);
        }

        var first = await SendAsync();
        Assert.True(first.StatusCode == HttpStatusCode.Created,
            $"Expected 201 but got {(int)first.StatusCode}: {await first.Content.ReadAsStringAsync()}");

        var second = await SendAsync();
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(second.Headers.TryGetValues("Idempotent-Replay", out var replay));
        Assert.Equal("true", Assert.Single(replay));

        using var scope = env.Factory.Services.CreateScope();
        var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();
        Assert.Single(await cashDb.Receivables.Where(r => r.SourceId == sourceId).ToListAsync());
    }

    [Fact]
    public async Task PayableEndpoints_FilterList_AllowMemberProject_AndDenyCrossProject()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;

        // List without projectId filters to projects the user is a member of.
        var listAll = await client.GetAsync("/api/v1/cash/payables");
        Assert.Equal(HttpStatusCode.OK, listAll.StatusCode);
        using (var doc = JsonDocument.Parse(await listAll.Content.ReadAsStringAsync()))
        {
            var items = doc.RootElement.GetProperty("items").EnumerateArray().ToList();
            var item = Assert.Single(items);
            Assert.Equal(env.ProjectA, item.GetProperty("projectId").GetGuid());
            Assert.NotEqual(env.PayableB, item.GetProperty("id").GetGuid());
        }

        // Explicit visible project succeeds.
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/payables?projectId={env.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/payables/{env.PayableA}")).StatusCode);

        // Cross-project list, detail and mark-paid are denied.
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/payables?projectId={env.ProjectB}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/payables/{env.PayableB}")).StatusCode);

        var markPaidB = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableB}/mark-paid",
            new MarkPaidRequest(new DateOnly(2026, 12, 15), 400m));
        Assert.Equal(HttpStatusCode.NotFound, markPaidB.StatusCode);

        // Denied cross-project write did not mutate project B data.
        using (var scope = env.Factory.Services.CreateScope())
        {
            var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();
            var projectBPayables = await cashDb.Payables
                .Where(p => p.ProjectId == env.ProjectB)
                .ToListAsync();
            var unchangedB = Assert.Single(projectBPayables);
            Assert.Equal(env.PayableB, unchangedB.Id);
            Assert.False(unchangedB.Paid);
            Assert.Null(unchangedB.PaidDate);
            Assert.Null(unchangedB.PaidAmountBase);
            Assert.Equal(0, unchangedB.RowVersion);
        }

        // Write on the member project succeeds.
        var markPaidA = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/mark-paid",
            new MarkPaidRequest(new DateOnly(2026, 12, 15), 400m));
        Assert.Equal(HttpStatusCode.NoContent, markPaidA.StatusCode);
    }

    [Fact]
    public async Task PayableProposeAndPlan_EnforceProjectAccess_AndConfirmProposedDate()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;
        var proposed = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));

        // Cross-project propose and plan are denied and do not mutate project B.
        var proposeB = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableB}/propose",
            new PlanPayableRequest(Priority: 2, ProposedPayDate: proposed, PlannedPayReason: "supplier request"));
        Assert.Equal(HttpStatusCode.NotFound, proposeB.StatusCode);

        var planB = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableB}/plan",
            new PlanPayableRequest(Priority: 1, PlannedPayDate: proposed, PlannedPayReason: "finance plan"));
        Assert.Equal(HttpStatusCode.NotFound, planB.StatusCode);

        // Member project: procurement proposes, finance confirms the proposed date.
        var proposeA = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/propose",
            new PlanPayableRequest(Priority: 2, ProposedPayDate: proposed, PlannedPayReason: "supplier request"));
        Assert.True(proposeA.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)proposeA.StatusCode}: {await proposeA.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await proposeA.Content.ReadAsStringAsync()))
        {
            Assert.Equal("matched", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(2, doc.RootElement.GetProperty("priority").GetInt32());
            Assert.Equal(proposed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), doc.RootElement.GetProperty("proposedPayDate").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("plannedPayDate").ValueKind);
        }

        var planA = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/plan",
            new PlanPayableRequest(Confirm: true));
        Assert.True(planA.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)planA.StatusCode}: {await planA.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await planA.Content.ReadAsStringAsync()))
        {
            Assert.Equal(proposed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), doc.RootElement.GetProperty("plannedPayDate").GetString());
            Assert.Equal("supplier request", doc.RootElement.GetProperty("plannedPayReason").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("proposedPayDate").ValueKind);
        }

        // Denied writes left project B unchanged; accepted writes advanced project A only.
        using var scope = env.Factory.Services.CreateScope();
        var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();
        var payableB = Assert.Single(await cashDb.Payables.Where(p => p.ProjectId == env.ProjectB).ToListAsync());
        Assert.Equal("matched", payableB.Status);
        Assert.Null(payableB.ProposedPayDate);
        Assert.Null(payableB.PlannedPayDate);
        Assert.Equal(0, payableB.RowVersion);

        var payableA = Assert.Single(await cashDb.Payables.Where(p => p.ProjectId == env.ProjectA).ToListAsync());
        Assert.Equal(proposed, payableA.PlannedPayDate);
        Assert.Equal(2, payableA.Priority);
        Assert.Equal(2, payableA.RowVersion);

        // CSH-201 change signal: planning the payable marks project A dirty only.
        var dirty = Assert.Single(await cashDb.ForecastDirtyStates
            .Where(d => d.ProjectId == env.ProjectA).ToListAsync());
        Assert.Equal("payable.planned", dirty.Reason);
        Assert.False(await cashDb.ForecastDirtyStates.AnyAsync(d => d.ProjectId == env.ProjectB));
    }

    [Fact]
    public async Task PayableProposal_CanBeRejectedResubmitted_AndAudited()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;
        var firstDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));
        var secondDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(8));

        var propose1 = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/propose",
            new PlanPayableRequest(Priority: 2, ProposedPayDate: firstDate, PlannedPayReason: "supplier request"));
        Assert.True(propose1.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)propose1.StatusCode}: {await propose1.Content.ReadAsStringAsync()}");

        var reject = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/plan",
            new PlanPayableRequest(PlannedPayReason: "date too early", Reject: true));
        Assert.True(reject.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)reject.StatusCode}: {await reject.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await reject.Content.ReadAsStringAsync()))
        {
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("proposedPayDate").ValueKind);
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("plannedPayDate").ValueKind);
        }

        var propose2 = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/propose",
            new PlanPayableRequest(ProposedPayDate: secondDate, PlannedPayReason: "revised request"));
        Assert.Equal(HttpStatusCode.OK, propose2.StatusCode);

        var confirm = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableA}/plan",
            new PlanPayableRequest(Confirm: true));
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var history = await client.GetAsync($"/api/v1/cash/payables/{env.PayableA}/history");
        Assert.True(history.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)history.StatusCode}: {await history.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await history.Content.ReadAsStringAsync()))
        {
            var actions = doc.RootElement.EnumerateArray()
                .Select(e => e.GetProperty("action").GetString()).ToList();
            Assert.Equal(["proposed", "rejected", "proposed", "confirmed"], actions);
            var last = doc.RootElement.EnumerateArray().Last();
            Assert.Equal(secondDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                last.GetProperty("plannedPayDate").GetString());
        }

        // History of another project is denied.
        var denied = await client.GetAsync($"/api/v1/cash/payables/{env.PayableB}/history");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
    }

    [Fact]
    public async Task ForecastSettings_GetPut_AllowMemberAndDenyCrossProject_AndValidateInput()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;

        var before = await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectA}");
        Assert.True(before.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)before.StatusCode}: {await before.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await before.Content.ReadAsStringAsync()))
        {
            Assert.False(doc.RootElement.GetProperty("configured").GetBoolean());
            Assert.Equal("SAR", doc.RootElement.GetProperty("currency").GetString());
        }

        var putA = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectA}",
            new UpdateForecastSettingsRequest(15_000m, "sar", new DateOnly(2026, 12, 1)));
        Assert.True(putA.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)putA.StatusCode}: {await putA.Content.ReadAsStringAsync()}");

        var after = await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectA}");
        using (var doc = JsonDocument.Parse(await after.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("configured").GetBoolean());
            Assert.Equal(15_000m, doc.RootElement.GetProperty("openingBalanceAmount").GetDecimal());
            Assert.Equal("SAR", doc.RootElement.GetProperty("currency").GetString());
            Assert.Equal("2026-12-01", doc.RootElement.GetProperty("openingBalanceDate").GetString());
        }

        // Invalid currency and future date are rejected with 422.
        var badCurrency = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectA}",
            new UpdateForecastSettingsRequest(100m, "US", new DateOnly(2026, 12, 1)));
        Assert.Equal((HttpStatusCode)422, badCurrency.StatusCode);
        var futureDate = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectA}",
            new UpdateForecastSettingsRequest(100m, "SAR", new DateOnly(2099, 1, 1)));
        Assert.Equal((HttpStatusCode)422, futureDate.StatusCode);

        // Cross-project GET and PUT are denied.
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectB}")).StatusCode);
        var putB = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectB}",
            new UpdateForecastSettingsRequest(100m, "SAR", new DateOnly(2026, 12, 1)));
        Assert.Equal(HttpStatusCode.NotFound, putB.StatusCode);
    }

    [Fact]
    public async Task ForecastSettings_ViewOnlyPermission_AllowsGet_AndForbidsPut()
    {
        using var env = await CreateEnvironmentAsync(permissionCodes: [CashPermissions.ForecastView]);
        var client = env.Client;

        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectA}")).StatusCode);
        var put = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectA}",
            new UpdateForecastSettingsRequest(1_000m, "SAR", new DateOnly(2026, 12, 1)));
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectB}")).StatusCode);
    }

    [Fact]
    public async Task ForecastSettings_WriteOnlyPermission_AllowsPut_PersistsDirtySignal_AndForbidsGet()
    {
        using var env = await CreateEnvironmentAsync(permissionCodes: [CashPermissions.PayablePlan]);
        var client = env.Client;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectA}")).StatusCode);
        var put = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectA}",
            new UpdateForecastSettingsRequest(2_500m, "SAR", new DateOnly(2026, 12, 1)));
        Assert.True(put.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)put.StatusCode}: {await put.Content.ReadAsStringAsync()}");

        var deniedCrossProject = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectB}",
            new UpdateForecastSettingsRequest(1_000m, "SAR", new DateOnly(2026, 12, 1)));
        Assert.Equal(HttpStatusCode.NotFound, deniedCrossProject.StatusCode);

        using var scope = env.Factory.Services.CreateScope();
        var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();
        var setting = await cashDb.ForecastSettings
            .SingleAsync(s => s.ProjectId == env.ProjectA);
        Assert.Equal(2_500m, setting.OpeningBalanceAmount);
        var dirty = await cashDb.ForecastDirtyStates
            .SingleAsync(d => d.ProjectId == env.ProjectA);
        Assert.Equal(ForecastDirtyReasons.ForecastSettingsUpdated, dirty.Reason);
        Assert.Equal(1, dirty.Version);
        Assert.False(await cashDb.ForecastSettings.AnyAsync(s => s.ProjectId == env.ProjectB));
        Assert.False(await cashDb.ForecastDirtyStates.AnyAsync(d => d.ProjectId == env.ProjectB));
    }

    [Fact]
    public async Task ForecastSettings_WithoutRelevantPermission_DeniesGetAndPut()
    {
        using var env = await CreateEnvironmentAsync(permissionCodes: []);
        var client = env.Client;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/v1/cash/forecast/settings?projectId={env.ProjectA}")).StatusCode);
        var put = await client.PutAsJsonAsync(
            $"/api/v1/cash/forecast/settings?projectId={env.ProjectA}",
            new UpdateForecastSettingsRequest(1_000m, "SAR", new DateOnly(2026, 12, 1)));
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
    }

    [Fact]
    public async Task ForecastEndpoints_AllowMemberProject_AndDenyCrossProject()
    {
        using var env = await CreateEnvironmentAsync();
        var client = env.Client;
        const string startWeek = "2026-12-12";

        // Single-project forecast succeeds for member project and denies other project.
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/forecast?projectId={env.ProjectA}&startWeek={startWeek}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/forecast?projectId={env.ProjectB}&startWeek={startWeek}")).StatusCode);

        // Consolidated forecast succeeds only when every requested project is visible.
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/forecast/consolidated?projectIds={env.ProjectA}&startWeek={startWeek}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/forecast/consolidated?projectIds={env.ProjectB}&startWeek={startWeek}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/cash/forecast/consolidated?projectIds={env.ProjectA}&projectIds={env.ProjectB}&startWeek={startWeek}")).StatusCode);
    }

    [Fact]
    public async Task ProjectViewAll_AllowsCrossProjectReads_ButDeniesCrossProjectWrites()
    {
        using var env = await CreateEnvironmentAsync(includeViewAll: true);
        var client = env.Client;
        const string startWeek = "2026-12-12";

        // Lists without projectId include both projects when the user has platform.project.view_all.
        var receivableList = await client.GetAsync("/api/v1/cash/receivables");
        Assert.True(receivableList.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)receivableList.StatusCode}: {await receivableList.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await receivableList.Content.ReadAsStringAsync()))
        {
            var projectIds = doc.RootElement.GetProperty("items").EnumerateArray()
                .Select(i => i.GetProperty("projectId").GetGuid()).ToHashSet();
            Assert.Contains(env.ProjectA, projectIds);
            Assert.Contains(env.ProjectB, projectIds);
        }

        var payableList = await client.GetAsync("/api/v1/cash/payables");
        Assert.True(payableList.StatusCode == HttpStatusCode.OK,
            $"Expected 200 but got {(int)payableList.StatusCode}: {await payableList.Content.ReadAsStringAsync()}");
        using (var doc = JsonDocument.Parse(await payableList.Content.ReadAsStringAsync()))
        {
            var projectIds = doc.RootElement.GetProperty("items").EnumerateArray()
                .Select(i => i.GetProperty("projectId").GetGuid()).ToHashSet();
            Assert.Contains(env.ProjectA, projectIds);
            Assert.Contains(env.ProjectB, projectIds);
        }

        // Cross-project reads succeed for receivables, payables and both forecast endpoints.
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/receivables?projectId={env.ProjectB}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/receivables/{env.ReceivableB}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/payables?projectId={env.ProjectB}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/payables/{env.PayableB}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/forecast?projectId={env.ProjectB}&startWeek={startWeek}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/cash/forecast/consolidated?projectIds={env.ProjectA}&projectIds={env.ProjectB}&startWeek={startWeek}")).StatusCode);

        // Cross-project writes are still denied even with view_all.
        var deniedSourceId = Guid.NewGuid();
        var createB = await PostWithIdempotencyKeyAsync(client, "/api/v1/cash/receivables", new CreateReceivableRequest(
            env.ProjectB, "payment_cert", deniedSourceId, 1, new DateOnly(2026, 12, 20),
            1000m, "SAR", 80, null));
        Assert.Equal(HttpStatusCode.NotFound, createB.StatusCode);

        var markReceivedB = await client.PatchAsJsonAsync(
            $"/api/v1/cash/receivables/{env.ReceivableB}/mark-received",
            new MarkReceivedRequest(new DateOnly(2026, 12, 15), 950m));
        Assert.Equal(HttpStatusCode.NotFound, markReceivedB.StatusCode);

        var markPaidB = await client.PatchAsJsonAsync(
            $"/api/v1/cash/payables/{env.PayableB}/mark-paid",
            new MarkPaidRequest(new DateOnly(2026, 12, 15), 400m));
        Assert.Equal(HttpStatusCode.NotFound, markPaidB.StatusCode);

        // Denied cross-project writes did not mutate project B rows.
        using var scope = env.Factory.Services.CreateScope();
        var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();
        var projectBReceivables = await cashDb.Receivables
            .Where(r => r.ProjectId == env.ProjectB)
            .ToListAsync();
        var receivableB = Assert.Single(projectBReceivables);
        Assert.Equal(env.ReceivableB, receivableB.Id);
        Assert.DoesNotContain(projectBReceivables, r => r.SourceId == deniedSourceId);
        Assert.False(receivableB.Received);
        Assert.Null(receivableB.ReceivedDate);
        Assert.Null(receivableB.ReceivedAmountBase);
        Assert.Equal(0, receivableB.RowVersion);

        var projectBPayables = await cashDb.Payables
            .Where(p => p.ProjectId == env.ProjectB)
            .ToListAsync();
        var payableB = Assert.Single(projectBPayables);
        Assert.Equal(env.PayableB, payableB.Id);
        Assert.False(payableB.Paid);
        Assert.Null(payableB.PaidDate);
        Assert.Null(payableB.PaidAmountBase);
        Assert.Equal(0, payableB.RowVersion);
    }

    private static Task<HttpResponseMessage> PostWithIdempotencyKeyAsync(
        HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return client.SendAsync(request);
    }

    private static async Task<CashApiEnvironment> CreateEnvironmentAsync(
        bool includeViewAll = false,
        IReadOnlyCollection<string>? permissionCodes = null)
    {
        var dbName = Guid.NewGuid().ToString("N");
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>((_, options) =>
                    options.UseInMemoryDatabase("cash_api_plt_" + dbName));

                services.RemoveAll<DbContextOptions<CashDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<CashDbContext>>();
                services.AddDbContext<CashDbContext>((_, options) =>
                    options.UseInMemoryDatabase("cash_api_cash_" + dbName));

                services.RemoveAll<IEntitlementService>();
                services.AddSingleton<IEntitlementService, ActiveEntitlementService>();
            });
        });

        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var projectA = Guid.NewGuid();
        var projectB = Guid.NewGuid();
        var actorId = userId;
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tenantIdVo = TenantId.From(tenantId);
            var now = clock.UtcNow;

            var tenant = Tenant.Create(tenantId, "t-" + tenantId.ToString("N")[..8], "شركة", "Company", "growth");
            tenant.Activate();
            db.Tenants.Add(tenant);

            var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
            user.SetPassword("hashed_pw", now);
            db.Users.Add(user);

            var role = Role.CreateSystem(
                Guid.NewGuid(), tenantIdVo, "tenant_admin", "مدير", "Admin", "Admin",
                Role.AudienceInternal, true, now);
            db.Roles.Add(role);

            var effectivePermissions = permissionCodes
                ?? (includeViewAll
                    ? CashPermissionCodes.Append("platform.project.view_all").ToArray()
                    : CashPermissionCodes);
            foreach (var code in effectivePermissions)
            {
                var parts = code.Split('.');
                var permission = Permission.Create(Guid.NewGuid(), code, parts[0], parts[1], parts[2], code, code, code);
                db.Permissions.Add(permission);
                db.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(), tenantIdVo, role.Id, permission.Id, FieldScope.All, now));
            }

            db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));

            // Member of project A only; project B is not visible.
            db.ProjectMembers.Add(ProjectMember.Create(
                Guid.NewGuid(), tenantIdVo, projectA, userId, null, null, null, actorId, now));

            await db.SaveChangesAsync();
        }

        Guid receivableA, receivableB, payableA, payableB;
        using (var scope = factory.Services.CreateScope())
        {
            var cashDb = scope.ServiceProvider.GetRequiredService<CashDbContext>();

            var recA = Receivable.Create(tenantId, projectA, "payment_cert", Guid.NewGuid(), 1,
                new DateOnly(2026, 12, 20), 1000m, "SAR", 80, actorId, clock);
            var recB = Receivable.Create(tenantId, projectB, "payment_cert", Guid.NewGuid(), 1,
                new DateOnly(2026, 12, 21), 2000m, "SAR", 80, actorId, clock);
            var payA = Payable.Create(tenantId, projectA, "supplier_invoice", Guid.NewGuid(), 1,
                new DateOnly(2026, 12, 22), 500m, "SAR", actorId, clock);
            var payB = Payable.Create(tenantId, projectB, "supplier_invoice", Guid.NewGuid(), 1,
                new DateOnly(2026, 12, 23), 700m, "SAR", actorId, clock);

            cashDb.Receivables.AddRange(recA, recB);
            cashDb.Payables.AddRange(payA, payB);
            await cashDb.SaveChangesAsync();

            receivableA = recA.Id;
            receivableB = recB.Id;
            payableA = payA.Id;
            payableB = payB.Id;
        }

        string token;
        using (var scope = factory.Services.CreateScope())
        {
            token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
                UserId.From(userId), TenantId.From(tenantId), $"u-{userId:N}@acme.test",
                roles: [], permissions: []);
        }

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return new CashApiEnvironment(
            factory, client, projectA, projectB,
            receivableA, receivableB, payableA, payableB);
    }

    private sealed class CashApiEnvironment(
        WebApplicationFactory<Program> factory,
        HttpClient client,
        Guid projectA,
        Guid projectB,
        Guid receivableA,
        Guid receivableB,
        Guid payableA,
        Guid payableB) : IDisposable
    {
        public WebApplicationFactory<Program> Factory { get; } = factory;
        public HttpClient Client { get; } = client;
        public Guid ProjectA { get; } = projectA;
        public Guid ProjectB { get; } = projectB;
        public Guid ReceivableA { get; } = receivableA;
        public Guid ReceivableB { get; } = receivableB;
        public Guid PayableA { get; } = payableA;
        public Guid PayableB { get; } = payableB;

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class ActiveEntitlementService : IEntitlementService
    {
        public Task<EffectiveEntitlementStatus> GetModuleStatusAsync(
            Guid tenantId, string moduleCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectiveEntitlementStatus.Active);

        public Task<bool> IsEnabledAsync(
            Guid tenantId, string moduleCode, string? featureCode = null,
            CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<EntitlementSnapshotDto> GetSnapshotAsync(
            Guid tenantId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<LimitCheckResultDto> CheckLimitAsync(
            Guid tenantId, string metric, decimal currentUsage,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new LimitCheckResultDto(
                metric, currentUsage, null, LimitCheckStatus.Allowed, null));

        public void InvalidateTenantCache(Guid tenantId) { }
    }
}
