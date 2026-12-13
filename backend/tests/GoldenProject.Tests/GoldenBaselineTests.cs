using System.Net;
using System.Net.Http.Json;
using Construction.Cost.Contracts.Queries;
using Construction.GoldenProject.Tests.Seed;
using Construction.GoldenProject.Tests.Support;
using Construction.Kernel.Tenancy;
using Construction.Planning.Contracts.Dtos;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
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
        var position = Assert.Single(await CostPositionAsync(golden, halfway));
        Assert.Equal(GoldenData.PlumbingBac, position.Budget);
        Assert.Equal(50m, position.PlannedPercent);
        Assert.Equal(GoldenData.PlumbingBac / 2, position.Pv);
        Assert.Null(position.Committed);
        Assert.Null(position.Cpi);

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

    private async Task<IReadOnlyList<WorkPackageCostPosition>> CostPositionAsync(GoldenTenant golden, DateOnly asOf)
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
