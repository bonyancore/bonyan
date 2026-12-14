using System.Net;
using System.Net.Http.Json;
using Construction.Core.Contracts.Dtos;
using Construction.Cost.Contracts.Queries;
using Construction.GoldenProject.Tests.Seed;
using Construction.GoldenProject.Tests.Support;
using Construction.Kernel.Tenancy;
using Construction.Planning.Contracts.Dtos;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Reporting.Contracts.Dtos;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.GoldenProject.Tests;

[Collection(GoldenTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class GoldenBaselineTests(GoldenFixture fixture)
{
    private const string Api = "/api/v1/planning";
    private static readonly DateOnly Sunday = new(2027, 1, 3);

    private GoldenTenantSeeder Seeder => new(fixture.Factory);

    [DockerFact]
    public async Task Schedule_IsCalculated_Baselined_AndRevised()
    {
        var golden = fixture.Tenant;
        using var manager = Seeder.ClientFor(golden.TenantId, golden.Users["project_manager"]);
        using var superintendent = Seeder.ClientFor(golden.TenantId, golden.Users["superintendent"]);

        await AddMembersAsync(golden, "project_manager", "superintendent");

        var schedule = await SendAsync<ScheduleDto>(manager, HttpMethod.Post,
            $"{Api}/projects/{golden.ProjectId}/schedule", new CreateScheduleRequest("Golden", Sunday, Sunday));
        var first = await AddTaskAsync(manager, schedule.Id, golden.PlumbingWorkPackageId, "A");
        var second = await AddTaskAsync(manager, schedule.Id, golden.PlumbingWorkPackageId, "B");
        await SendAsync<ActivityDependencyDto>(manager, HttpMethod.Post, $"{Api}/activities/{second}/dependencies",
            new CreateDependencyRequest(first, "fs", 0), await ScheduleTagAsync(manager, schedule.Id));

        // A dirty schedule cannot be baselined.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(manager, HttpMethod.Post,
            $"{Api}/projects/{golden.ProjectId}/baselines", new CreateBaselineRequest("First")));

        var calculated = await CalculateAsync(manager, schedule.Id);
        Assert.False(calculated.IsDirty);
        Assert.Equal(new DateOnly(2027, 1, 28), calculated.FinishDate);

        var draft = await SendAsync<BaselineDto>(manager, HttpMethod.Post,
            $"{Api}/projects/{golden.ProjectId}/baselines", new CreateBaselineRequest("First"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(superintendent, HttpMethod.Post,
            $"{Api}/baselines/{draft.Id}/approve", new ApproveBaselineRequest(), Tag(draft)));

        var approved = await SendAsync<BaselineDto>(manager, HttpMethod.Post,
            $"{Api}/baselines/{draft.Id}/approve", new ApproveBaselineRequest(), Tag(draft));
        Assert.Equal("approved", approved.Status);
        Assert.True(approved.IsCurrent);
        Assert.Equal("budget", approved.WeightBasis);

        // Working day 10 of 20.
        var halfway = new DateOnly(2027, 1, 14);
        Assert.Equal(50m, await PlannedAsync(manager, golden.ProjectId, halfway, golden.PlumbingWorkPackageId));
        Assert.InRange((await PlannedAsync(manager, golden.ProjectId, halfway, null))!.Value, 45m, 55m);

        // Cost received the curve: PV is half of the plumbing budget, and nothing was spent yet.
        await OutboxDrain.RunAsync(fixture.Factory.Services);
        var position = Assert.Single((await CostPositionAsync(golden, halfway)).WorkPackages);
        Assert.Equal(GoldenData.PlumbingBac, position.Budget);
        Assert.Equal(50m, position.PlannedPercent);
        Assert.Equal(GoldenData.PlumbingBac / 2, position.Pv);
        Assert.Null(position.Committed);
        Assert.Null(position.Cpi);

        // The dashboard shows the same budget; unknown money stays null and is absent without the permission.
        var dashboardUrl = $"/api/v1/reporting/projects/{golden.ProjectId}/dashboard";
        var dashboard = await manager.GetFromJsonAsync<ProjectDashboardDto>(dashboardUrl);
        Assert.Equal(GoldenData.PlumbingBac, dashboard!.Cost!.Budget);
        Assert.Null(dashboard.Cost.Committed);
        var scorecard = await manager.GetFromJsonAsync<List<TradeScorecardRowDto>>(
            $"/api/v1/reporting/projects/{golden.ProjectId}/trade-scorecard");
        var plumbing = scorecard!.Single(x => x.WorkPackageId == golden.PlumbingWorkPackageId);
        Assert.Equal("not_started", plumbing.Status);
        Assert.NotNull(plumbing.Code);
        // Every consumer of every event succeeded: none is left waiting for a retry.
        await using (var connection = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT string_agg(DISTINCT type, ', ') FROM platform.outbox WHERE dispatched_at IS NULL", connection);
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            Assert.Equal(string.Empty, reader.IsDBNull(0) ? string.Empty : reader.GetString(0));
        }
        Assert.Equal("no_budget", scorecard!.Single(x => x.WorkPackageId == golden.ConcreteWorkPackageId).Status);
        Assert.DoesNotContain("\"cost\"", await superintendent.GetStringAsync(dashboardUrl), StringComparison.Ordinal);
        using var foreman = Seeder.ClientFor(golden.TenantId, golden.Users["foreman"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await foreman.GetAsync(dashboardUrl)).StatusCode);

        // Verified progress reaches the scorecard: half of one of the two equal plumbing tasks.
        var stages = await SendAsync<List<WorkPackageStageDto>>(manager, HttpMethod.Put,
            $"{Api}/work-packages/{golden.PlumbingWorkPackageId}/stages?projectId={golden.ProjectId}",
            new ConfigureWorkPackageStagesInput([new WorkPackageStageInput("Rough-in", 100)]));
        var entry = await SendAsync<ProgressEntryDto>(superintendent, HttpMethod.Post, $"{Api}/progress-entries",
            new CreateProgressEntryInput(first, DateOnly.FromDateTime(DateTime.UtcNow), null, null, null,
                [new StageProgressInput(stages[0].Id, 50)]));
        await SendAsync<ProgressEntryDto>(manager, HttpMethod.Post, $"{Api}/progress-entries/{entry.Id}/verify",
            new VerifyProgressEntryInput(null), Construction.Web.ETag.ETagHelper.ToETag(entry.RowVersion));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var progressed = await manager.GetFromJsonAsync<TradeScorecardRowDto>(
            $"/api/v1/reporting/projects/{golden.ProjectId}/trade-scorecard/{golden.PlumbingWorkPackageId}");
        Assert.Equal(0.25m, progressed!.ActualPct);
        Assert.Equal("on_track", progressed.Status);

        // A renamed work package shows its new name.
        var workPackageUrl = $"/api/v1/core/work-packages/{golden.PlumbingWorkPackageId}";
        using var current = await manager.GetAsync(workPackageUrl);
        await SendAsync<object>(manager, HttpMethod.Patch, workPackageUrl,
            new UpdateWorkPackageRequest(NameAr: "سباكة معدلة"), current.Headers.ETag!.ToString());
        await OutboxDrain.RunAsync(fixture.Factory.Services);
        var scorecardUrl = $"/api/v1/reporting/projects/{golden.ProjectId}/trade-scorecard/{golden.PlumbingWorkPackageId}";
        Assert.Equal("سباكة معدلة", (await manager.GetFromJsonAsync<TradeScorecardRowDto>(scorecardUrl))!.NameAr);

        var projectPct = (await manager.GetFromJsonAsync<ProjectDashboardDto>(dashboardUrl))!.ActualPct;
        Assert.NotNull(projectPct);

        // A project whose events happened before Reporting existed is filled on first read.
        await using (var admin = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await admin.OpenAsync();
            await using var wipe = new NpgsqlCommand(
                "DELETE FROM reporting.rm_project; DELETE FROM reporting.rm_trade_scorecard;", admin);
            await wipe.ExecuteNonQueryAsync();
        }

        var backfilled = await manager.GetFromJsonAsync<TradeScorecardRowDto>(scorecardUrl);
        Assert.Equal("سباكة معدلة", backfilled!.NameAr);
        Assert.Equal(progressed.Code, backfilled.Code);
        Assert.Equal(0.25m, backfilled.ActualPct);
        Assert.Equal(projectPct, (await manager.GetFromJsonAsync<ProjectDashboardDto>(dashboardUrl))!.ActualPct);

        Assert.True(await ReportRowsAsync(golden.TenantId) > 0);
        Assert.Equal(0, await ReportRowsAsync(Guid.NewGuid()));

        // The same events delivered again change nothing.
        var before = await ReportSnapshotAsync();
        await using (var admin = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await admin.OpenAsync();
            await using var redeliver = new NpgsqlCommand(
                "UPDATE platform.outbox SET dispatched_at = NULL, next_attempt_at = now() WHERE type LIKE 'core.%' OR type LIKE 'planning.%'", admin);
            Assert.True(await redeliver.ExecuteNonQueryAsync() > 0);
        }

        await OutboxDrain.RunAsync(fixture.Factory.Services);
        Assert.Equal(before, await ReportSnapshotAsync());

        // The web client is generated from this document, so the new endpoints must declare what they return.
        using var anonymous = fixture.Factory.CreateClient();
        var openApi = await anonymous.GetStringAsync("/openapi/v1.json");
        Assert.Contains("ProjectDashboardDto", openApi, StringComparison.Ordinal);

        var revision = await SendAsync<BaselineDto>(manager, HttpMethod.Post,
            $"{Api}/projects/{golden.ProjectId}/baselines", new CreateBaselineRequest("Second"));
        Assert.Equal(2, revision.Version);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(manager, HttpMethod.Post,
            $"{Api}/baselines/{revision.Id}/approve", new ApproveBaselineRequest(), Tag(revision)));
        await SendAsync<BaselineDto>(manager, HttpMethod.Post, $"{Api}/baselines/{revision.Id}/approve",
            new ApproveBaselineRequest("client asked for a new plan"), Tag(revision));

        var all = await manager.GetFromJsonAsync<List<BaselineDto>>($"{Api}/projects/{golden.ProjectId}/baselines");
        Assert.Equal(["approved", "superseded"], all!.OrderByDescending(x => x.Version).Select(x => x.Status));

        Assert.Equal(1, await EventCountAsync("planning.schedule.baselined.v1"));
        Assert.Equal(1, await EventCountAsync("planning.schedule.revised.v1"));
    }

    private async Task AddMembersAsync(GoldenTenant golden, params string[] roles)
    {
        foreach (var role in roles)
        {
            // One scope per member: the service commits on its own scoped DbContext.
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
                .BeginScope(TenantId.From(golden.TenantId));
            var members = scope.ServiceProvider.GetRequiredService<IProjectMembershipService>();
            var added = await members.AddMemberAsync(golden.TenantId, golden.ProjectId, golden.Users["tenant_admin"],
                new AddProjectMemberRequest(golden.Users[role]));
            Assert.True(added.IsSuccess, added.IsFailure ? added.Error.Code : string.Empty);
        }
    }

    private async Task<ProjectCostPosition> CostPositionAsync(GoldenTenant golden, DateOnly asOf)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(golden.TenantId));
        return await scope.ServiceProvider.GetRequiredService<ICostPositionQuery>().GetAsync(golden.ProjectId, asOf);
    }

    private static async Task<Guid> AddTaskAsync(HttpClient client, Guid scheduleId, Guid workPackageId, string code)
    {
        var schedule = await client.GetFromJsonAsync<ScheduleDto>($"{Api}/schedules/{scheduleId}");
        var request = new CreateActivityRequest(code, code, null, $"Task {code}", "task", 10,
            WorkPackageId: workPackageId, PlannedQuantity: 100, UnitCode: "m2");
        var activity = await SendAsync<ActivityDto>(client, HttpMethod.Post, $"{Api}/schedules/{scheduleId}/activities",
            request, $"\"{schedule!.RowVersion}\"");
        return activity.Id;
    }

    private static async Task<string> ScheduleTagAsync(HttpClient client, Guid scheduleId)
    {
        var response = await client.GetAsync($"{Api}/schedules/{scheduleId}");
        return response.Headers.ETag!.ToString();
    }

    private static async Task<ScheduleDto> CalculateAsync(HttpClient client, Guid scheduleId) =>
        await SendAsync<ScheduleDto>(client, HttpMethod.Post, $"{Api}/schedules/{scheduleId}/calculate", null,
            await ScheduleTagAsync(client, scheduleId));

    private static string Tag(BaselineDto baseline) =>
        Construction.Web.ETag.ETagHelper.ToETag(unchecked((uint)baseline.RowVersion));

    private static async Task<decimal?> PlannedAsync(HttpClient client, Guid projectId, DateOnly asOf, Guid? workPackageId)
    {
        var query = $"asOf={asOf:yyyy-MM-dd}" + (workPackageId is null ? "" : $"&workPackageId={workPackageId}");
        var result = await client.GetFromJsonAsync<PlannedProgressDto>($"{Api}/projects/{projectId}/planned-progress?{query}");
        return result!.PlannedPct;
    }

    private static async Task<HttpResponseMessage> RequestAsync(
        HttpClient client, HttpMethod method, string url, object? body, string? ifMatch)
    {
        using var message = new HttpRequestMessage(method, url);
        if (body is not null)
            message.Content = JsonContent.Create(body, body.GetType());
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (ifMatch is not null)
            message.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return await client.SendAsync(message);
    }

    private static async Task<HttpStatusCode> StatusAsync(
        HttpClient client, HttpMethod method, string url, object? body, string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch);
        return response.StatusCode;
    }

    private static async Task<T> SendAsync<T>(
        HttpClient client, HttpMethod method, string url, object? body, string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch);
        Assert.True(response.IsSuccessStatusCode,
            $"{method} {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    /// <summary>Read as the application role, so row-level security decides what is visible.</summary>
    private async Task<long> ReportRowsAsync(Guid tenantId)
    {
        var builder = new NpgsqlConnectionStringBuilder(fixture.AdminConnectionString)
        {
            Username = "app",
            Password = "app_dev_pw"
        };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', @tenant, true);", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
        await using var count = new NpgsqlCommand(
            "SELECT (SELECT count(*) FROM reporting.rm_project) + (SELECT count(*) FROM reporting.rm_trade_scorecard)",
            connection, transaction);
        return (long)(await count.ExecuteScalarAsync())!;
    }

    private async Task<string> ReportSnapshotAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT string_agg(row_text, '|' ORDER BY row_text) FROM (
                SELECT concat_ws(',', project_id, work_package_id, code, name_ar, is_archived, actual_pct) AS row_text
                FROM reporting.rm_trade_scorecard
                UNION ALL
                SELECT concat_ws(',', project_id, code, name_ar, status, actual_pct) FROM reporting.rm_project) rows
            """, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> EventCountAsync(string eventType)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM platform.outbox WHERE type = @type", connection);
        command.Parameters.AddWithValue("type", eventType);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
