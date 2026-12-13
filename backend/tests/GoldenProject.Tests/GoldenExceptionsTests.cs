using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.GoldenProject.Tests.Seed;
using Construction.GoldenProject.Tests.Support;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Planning.Contracts.Dtos;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Jobs;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Core.Domain;
using Construction.Reporting.Infrastructure.Jobs;
using Construction.Web.ETag;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.GoldenProject.Tests;

[Collection(GoldenTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class GoldenExceptionsTests(GoldenFixture fixture)
{
    private const string PlanningApi = "/api/v1/planning";
    private const string ReportingApi = "/api/v1/reporting";
    private const string PurchaseOrderRecordType = "procurement.purchase_order.rpt202";

    private GoldenTenantSeeder Seeder => new(fixture.Factory);

    [DockerFact]
    public async Task Exceptions_And_ApprovalBacklog_EndToEnd_OnGoldenTenant()
    {
        var golden = fixture.Tenant;
        var adminId = golden.Users["tenant_admin"];
        var ownerId = golden.Users["owner_executive"];

        using var admin = Seeder.ClientFor(golden.TenantId, adminId);
        using var owner = Seeder.ClientFor(golden.TenantId, ownerId);
        using var manager = Seeder.ClientFor(golden.TenantId, golden.Users["project_manager"]);
        using var engineer = Seeder.ClientFor(golden.TenantId, golden.Users["cost_qs_engineer"]);
        using var superintendent = Seeder.ClientFor(golden.TenantId, golden.Users["superintendent"]);
        using var foreman = Seeder.ClientFor(golden.TenantId, golden.Users["foreman"]);

        // Build an isolated active project inside the golden tenant so sibling tests stay order-independent.
        var (projectId, plumbingWpId, costCodeId) = await CreateActiveProjectAsync(
            golden, "مشروع استثناءات 202", "RPT-202 Exceptions Project");
        await AddMembersAsync(
            golden.TenantId,
            projectId,
            adminId,
            golden.Users["project_manager"],
            golden.Users["cost_qs_engineer"],
            golden.Users["finance_controller"],
            golden.Users["superintendent"]);

        // Approve a 1,200,000 EGP plumbing budget, baseline a 20-day schedule at day 10 (PV=600k),
        // verify 40% progress (EV=480k, SPI=0.80) and post 540k accrued cost (CPI=0.8889, EAC=1,350k).
        await ApprovePlumbingBudgetAsync(engineer, owner, projectId, plumbingWpId, costCodeId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await SetupHalfwayBaselineAndFortyPctProgressAsync(manager, superintendent, projectId, plumbingWpId, today);
        await PostAccruedCostAsync(golden.TenantId, projectId, plumbingWpId, costCodeId, 540_000m, today);

        // Create an approval policy and open a pending approval on this project.
        await SendAsync<object>(admin, HttpMethod.Post, "/api/v1/platform/approvals/policies",
            new CreateApprovalPolicyRequest(
                Code: "rpt202-po-policy",
                RecordType: PurchaseOrderRecordType,
                MinAmount: 0m,
                MaxAmount: null,
                Currency: GoldenData.Currency,
                ProjectId: null,
                Trade: null,
                Priority: 10,
                EffectiveFrom: new DateOnly(2020, 1, 1),
                EffectiveTo: null,
                Steps: [new CreateApprovalStepRequest("user", [ownerId], null)]));

        var approvalInstanceId = await RequestApprovalAsync(
            golden.TenantId,
            golden.Users["procurement_officer"],
            projectId,
            900_000m);

        // 1. Pending approval appears live in the backlog with the right approvers and summary counts.
        var backlog = await manager.GetFromJsonAsync<List<ApprovalBacklogRowDto>>(
            $"{ReportingApi}/approval-backlog?projectId={projectId}");
        var backlogRow = Assert.Single(backlog!);
        Assert.Equal(approvalInstanceId, backlogRow.InstanceId);
        Assert.Equal([ownerId], backlogRow.ApproverIds);
        Assert.Equal(900_000m, backlogRow.Amount);
        Assert.False(backlogRow.IsOverdue);

        var byApprover = await manager.GetFromJsonAsync<List<BacklogSummaryRowDto>>(
            $"{ReportingApi}/approval-backlog/summary?groupBy=approver&projectId={projectId}");
        var approverSummary = Assert.Single(byApprover!);
        Assert.Equal(ownerId.ToString("D"), approverSummary.Key);
        Assert.Equal(1, approverSummary.Count);
        Assert.Equal(0, approverSummary.OverdueCount);

        var byType = await manager.GetFromJsonAsync<List<BacklogSummaryRowDto>>(
            $"{ReportingApi}/approval-backlog/summary?groupBy=recordType&projectId={projectId}");
        Assert.Equal(PurchaseOrderRecordType, Assert.Single(byType!).Key);

        // 2. Age the approval to 3 days -> overdue in backlog, and daily job opens warning approval_pending
        //    alongside trade_spi_low, trade_cpi_low and trade_over_budget.
        await SetApprovalAgeDaysAsync(approvalInstanceId, 3);
        var agedBacklog = Assert.Single(
            (await manager.GetFromJsonAsync<List<ApprovalBacklogRowDto>>(
                $"{ReportingApi}/approval-backlog?projectId={projectId}"))!);
        Assert.True(agedBacklog.IsOverdue);
        Assert.True(agedBacklog.WaitingHours >= 71m);

        var jobRun = await RunExceptionJobAsync(golden.TenantId);
        Assert.Equal(JobRunStatus.Succeeded, jobRun.Status);

        var firstPass = await manager.GetFromJsonAsync<List<ExceptionDto>>(
            $"{ReportingApi}/exceptions?projectId={projectId}");
        Assert.NotNull(firstPass);
        Assert.Contains(firstPass, x => x.RuleCode == ExceptionRuleCodes.ApprovalPending && x.Severity == ExceptionSeverities.Warning);
        Assert.Contains(firstPass, x => x.RuleCode == ExceptionRuleCodes.TradeSpiLow && x.Category == ExceptionCategories.Schedule);
        Assert.Contains(firstPass, x => x.RuleCode == ExceptionRuleCodes.TradeCpiLow && x.Category == ExceptionCategories.Cost);
        Assert.Contains(firstPass, x => x.RuleCode == ExceptionRuleCodes.TradeOverBudget && x.MeasureAmount == 150_000m);

        // 3. Running the engine twice produces the exact same rows (no duplicates).
        await EvaluateProjectAsync(golden.TenantId, projectId, today);
        var secondPass = await manager.GetFromJsonAsync<List<ExceptionDto>>(
            $"{ReportingApi}/exceptions?projectId={projectId}");
        Assert.Equal(
            firstPass.Select(x => x.Id).OrderBy(x => x),
            secondPass!.Select(x => x.Id).OrderBy(x => x));

        // 4. Age the approval to 6 days -> severity upgrades to critical on the same row.
        var approvalExcBefore = firstPass.Single(x => x.RuleCode == ExceptionRuleCodes.ApprovalPending);
        await SetApprovalAgeDaysAsync(approvalInstanceId, 6);
        await EvaluateProjectAsync(golden.TenantId, projectId, today);

        var approvalExcCritical = await manager.GetFromJsonAsync<ExceptionDto>(
            $"{ReportingApi}/exceptions/{approvalExcBefore.Id}");
        Assert.NotNull(approvalExcCritical);
        Assert.Equal(approvalExcBefore.Id, approvalExcCritical.Id);
        Assert.Equal(ExceptionSeverities.Critical, approvalExcCritical.Severity);

        // 5. Superintendent sees no cost category and no money fields anywhere (list, summary, or by-id).
        var supRawJson = await superintendent.GetStringAsync($"{ReportingApi}/exceptions?projectId={projectId}");
        Assert.DoesNotContain("\"measureAmount\"", supRawJson, StringComparison.OrdinalIgnoreCase);
        var supList = JsonSerializer.Deserialize<List<ExceptionDto>>(
            supRawJson,
            JsonSerializerOptions.Web)!;
        Assert.NotEmpty(supList);
        Assert.DoesNotContain(supList, x => x.Category == ExceptionCategories.Cost);

        var supSummary = await superintendent.GetFromJsonAsync<List<ExceptionSummaryDto>>(
            $"{ReportingApi}/exceptions/summary?projectId={projectId}");
        Assert.DoesNotContain(supSummary!, x => x.Category == ExceptionCategories.Cost);

        var costExceptionId = firstPass.First(x => x.Category == ExceptionCategories.Cost).Id;
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await superintendent.GetAsync($"{ReportingApi}/exceptions/{costExceptionId}")).StatusCode);

        // 6. Foreman gets 403 on reporting endpoints.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await foreman.GetAsync($"{ReportingApi}/exceptions?projectId={projectId}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await foreman.GetAsync($"{ReportingApi}/approval-backlog?projectId={projectId}")).StatusCode);

        // 7. Non-member project returns 404 (never 403) when queried by project_manager.
        var (unsharedProjectId, unsharedWpId, _) = await CreateActiveProjectAsync(
            golden, "مشروع غير مشترك", "RPT-202 Unshared Project");
        var unsharedApprovalId = await RequestApprovalAsync(
            golden.TenantId,
            golden.Users["procurement_officer"],
            unsharedProjectId,
            50_000m);
        await SetApprovalAgeDaysAsync(unsharedApprovalId, 3);
        await EvaluateProjectAsync(golden.TenantId, unsharedProjectId, today);
        var ownerUnsharedList = await owner.GetFromJsonAsync<List<ExceptionDto>>(
            $"{ReportingApi}/exceptions?projectId={unsharedProjectId}");
        var unsharedException = Assert.Single(ownerUnsharedList!);
        Assert.NotEqual(Guid.Empty, unsharedWpId);

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await manager.GetAsync($"{ReportingApi}/exceptions?projectId={unsharedProjectId}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await manager.GetAsync($"{ReportingApi}/exceptions/{unsharedException.Id}")).StatusCode);

        // 8. State transitions, validation (422 with Arabic/English problem+json) and If-Match concurrency (412/409).
        var spiExc = firstPass.Single(x => x.RuleCode == ExceptionRuleCodes.TradeSpiLow);
        var spiTag = ETagHelper.ToETag(unchecked((uint)spiExc.RowVersion));

        using (var missingReason = await RequestAsync(
                   manager,
                   HttpMethod.Post,
                   $"{ReportingApi}/exceptions/{spiExc.Id}/dismiss",
                   new DismissExceptionRequest("   "),
                   spiTag))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, missingReason.StatusCode);
            var bodyText = await missingReason.Content.ReadAsStringAsync();
            Assert.Contains(ReportingErrorCodes.ExceptionReasonRequired, bodyText, StringComparison.Ordinal);
            Assert.Contains(ReportingErrorCodes.Arabic(ReportingErrorCodes.ExceptionReasonRequired), bodyText, StringComparison.Ordinal);
        }

        // Stale ETag -> 412.
        Assert.Equal(
            HttpStatusCode.PreconditionFailed,
            await StatusAsync(manager, HttpMethod.Post, $"{ReportingApi}/exceptions/{spiExc.Id}/acknowledge", null, "\"999\""));

        // Acknowledge -> 200, RowVersion increments; second acknowledge -> 409.
        var acknowledged = await SendAsync<ExceptionDto>(
            manager,
            HttpMethod.Post,
            $"{ReportingApi}/exceptions/{spiExc.Id}/acknowledge",
            null,
            spiTag);
        Assert.Equal(ExceptionStates.Acknowledged, acknowledged.State);
        Assert.Equal(2, acknowledged.RowVersion);

        var ackTag = ETagHelper.ToETag(unchecked((uint)acknowledged.RowVersion));
        Assert.Equal(
            HttpStatusCode.Conflict,
            await StatusAsync(manager, HttpMethod.Post, $"{ReportingApi}/exceptions/{spiExc.Id}/acknowledge", null, ackTag));

        // Snooze hides from default list and wakes back to open when until date arrives.
        var snoozeUntil = today.AddDays(3);
        var snoozed = await SendAsync<ExceptionDto>(
            manager,
            HttpMethod.Post,
            $"{ReportingApi}/exceptions/{spiExc.Id}/snooze",
            new SnoozeExceptionRequest(snoozeUntil, "recovery crew scheduled"),
            ackTag);
        Assert.Equal(ExceptionStates.Snoozed, snoozed.State);

        var defaultOpenList = await manager.GetFromJsonAsync<List<ExceptionDto>>(
            $"{ReportingApi}/exceptions?projectId={projectId}");
        Assert.DoesNotContain(defaultOpenList!, x => x.Id == spiExc.Id);

        await EvaluateProjectAsync(golden.TenantId, projectId, snoozeUntil);
        var reopened = await manager.GetFromJsonAsync<ExceptionDto>($"{ReportingApi}/exceptions/{spiExc.Id}");
        Assert.Equal(ExceptionStates.Open, reopened!.State);

        // 9. Approve the pending approval -> disappears from backlog, and engine resolves with condition_cleared.
        var instanceUrl = $"/api/v1/platform/approvals/instances/{approvalInstanceId}";
        var instance = await owner.GetFromJsonAsync<ApprovalInstanceDto>(instanceUrl);
        await SendAsync<object>(
            owner,
            HttpMethod.Post,
            $"{instanceUrl}/approve",
            new ApprovalDecisionRequest("approved in RPT-202 test"),
            $"\"{instance!.RowVersion}\"");
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var backlogAfterApprove = await manager.GetFromJsonAsync<List<ApprovalBacklogRowDto>>(
            $"{ReportingApi}/approval-backlog?projectId={projectId}");
        Assert.Empty(backlogAfterApprove!);

        await EvaluateProjectAsync(golden.TenantId, projectId, today);
        var resolvedApprovalExc = await manager.GetFromJsonAsync<ExceptionDto>(
            $"{ReportingApi}/exceptions/{approvalExcBefore.Id}");
        Assert.Equal(ExceptionStates.Resolved, resolvedApprovalExc!.State);
        Assert.Equal("condition_cleared", resolvedApprovalExc.ResolvedReason);

        // 10. Rule overrides (tenant vs project) govern both ExceptionEngine and TradeStatusClassifier (§19).
        await SetTenantSpiRuleAsync(golden.TenantId, adminId, 0.75m);

        // Disabling without reason -> 422.
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            await StatusAsync(
                manager,
                HttpMethod.Put,
                $"{ReportingApi}/projects/{projectId}/exception-rules",
                new UpdateProjectExceptionRulesRequest(
                    [new ExceptionRuleOverrideInput(ExceptionRuleCodes.TradeSpiLow, false, null, null, null)])));

        // Project override 0.85 beats tenant 0.75 -> SPI 0.80 stays late on scorecard.
        var rulesAfterOverride = await SendAsync<List<ExceptionRuleDto>>(
            manager,
            HttpMethod.Put,
            $"{ReportingApi}/projects/{projectId}/exception-rules",
            new UpdateProjectExceptionRulesRequest(
                [new ExceptionRuleOverrideInput(ExceptionRuleCodes.TradeSpiLow, true, 0.85m, 0.70m, "strict project")]));
        Assert.True(rulesAfterOverride.Single(x => x.RuleCode == ExceptionRuleCodes.TradeSpiLow).IsOverridden);

        var scorecardStrict = await manager.GetFromJsonAsync<TradeScorecardRowDto>(
            $"{ReportingApi}/projects/{projectId}/trade-scorecard/{plumbingWpId}");
        Assert.Equal("late", scorecardStrict!.Status);

        // Clear project override -> inherits tenant 0.75 -> SPI 0.80 is no longer late!
        await SendAsync<List<ExceptionRuleDto>>(
            manager,
            HttpMethod.Put,
            $"{ReportingApi}/projects/{projectId}/exception-rules",
            new UpdateProjectExceptionRulesRequest(
                [new ExceptionRuleOverrideInput(ExceptionRuleCodes.TradeSpiLow, null, null, null, null)]));

        var scorecardRelaxed = await manager.GetFromJsonAsync<TradeScorecardRowDto>(
            $"{ReportingApi}/projects/{projectId}/trade-scorecard/{plumbingWpId}");
        Assert.NotEqual("late", scorecardRelaxed!.Status);

        // Re-apply an override so all 3 exception tables hold rows for the RLS verification below,
        // and clear the tenant rule afterwards so other projects use defaults.
        await SendAsync<List<ExceptionRuleDto>>(
            manager,
            HttpMethod.Put,
            $"{ReportingApi}/projects/{projectId}/exception-rules",
            new UpdateProjectExceptionRulesRequest(
                [new ExceptionRuleOverrideInput(ExceptionRuleCodes.TradeSpiLow, true, 0.85m, 0.70m, "restore")]));

        // 11. Tenant isolation (PostgreSQL RLS as role 'app' on all 3 new tables).
        var goldenCounts = await CountExceptionTablesAsAppRoleAsync(golden.TenantId);
        Assert.True(goldenCounts.Rules > 0);
        Assert.True(goldenCounts.Overrides > 0);
        Assert.True(goldenCounts.Exceptions > 0);

        var otherTenantCounts = await CountExceptionTablesAsAppRoleAsync(Guid.NewGuid());
        Assert.Equal((0L, 0L, 0L), otherTenantCounts);

        // Reset tenant rule back to default 0.85/0.70 so shared tenant state stays clean.
        await SetTenantSpiRuleAsync(golden.TenantId, adminId, 0.85m);

        // 12. OpenAPI exposes the new schemas, and outbox has zero undispatched events.
        using var anonymous = fixture.Factory.CreateClient();
        var openApi = await anonymous.GetStringAsync("/openapi/v1.json");
        Assert.Contains("ExceptionDto", openApi, StringComparison.Ordinal);
        Assert.Contains("ApprovalBacklogRowDto", openApi, StringComparison.Ordinal);
        Assert.Contains("BacklogSummaryRowDto", openApi, StringComparison.Ordinal);
        Assert.Contains("ExceptionRuleDto", openApi, StringComparison.Ordinal);

        await OutboxDrain.RunAsync(fixture.Factory.Services);
        await AssertNoUndispatchedOutboxEventsAsync();
    }

    [DockerFact]
    public void JobCatalog_Includes_ExceptionEvaluationJob_When_Reporting_Module_Enabled()
    {
        var catalogFromHost = fixture.Factory.Services.GetRequiredService<JobCatalog>();
        var job = Assert.Single(catalogFromHost.Jobs, j => j.JobName == ExceptionEvaluationJob.Name);
        Assert.Equal(Construction.Reporting.Contracts.ModuleInfo.EntitlementCode, job.ModuleCode);
        Assert.Equal("0 5 * * *", job.Cron);

        var disabledConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Modules:Platform"] = "true",
                ["Modules:Reporting"] = "false"
            })
            .Build();
        var disabledCatalog = new JobCatalog(
            fixture.Factory.Services.GetServices<Construction.Platform.Contracts.Jobs.IJob>(),
            PlatformInfrastructureRegistration.BindModuleOptions(disabledConfig));
        Assert.DoesNotContain(disabledCatalog.Jobs, j => j.JobName == ExceptionEvaluationJob.Name);
    }

    private async Task<(Guid ProjectId, Guid PlumbingWpId, Guid CostCodeId)> CreateActiveProjectAsync(
        GoldenTenant golden,
        string nameAr,
        string nameEn)
    {
        var actor = golden.Users["tenant_admin"];
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(golden.TenantId));

        var projects = scope.ServiceProvider.GetRequiredService<IProjectService>();
        var project = (await projects.CreateAsync(
            actor,
            new CreateProjectRequest(
                nameAr,
                "commercial",
                GoldenData.Currency,
                NameEn: nameEn,
                ClientPartyId: golden.ClientPartyId,
                PlannedStartDate: new DateOnly(2026, 1, 1),
                PlannedEndDate: new DateOnly(2026, 12, 31)))).Value;

        if (project.Status == "draft")
        {
            Assert.True((await projects.StartSetupAsync(project.Id, actor)).IsSuccess);
        }

        var trades = (await scope.ServiceProvider.GetRequiredService<ITradeService>().ListTradesAsync()).Value;
        var plumbingTrade = trades.Single(t => t.Code == GoldenData.PlumbingTradeCode);
        var workPackages = scope.ServiceProvider.GetRequiredService<IWorkPackageService>();
        var plumbingWp = (await workPackages.CreateAsync(
            actor,
            new CreateWorkPackageRequest(
                project.Id,
                plumbingTrade.Id,
                "أعمال السباكة",
                "Plumbing",
                plumbingTrade.DefaultProgressMethod,
                plumbingTrade.IsTimeRelated))).Value;

        var costCodeId = (await scope.ServiceProvider.GetRequiredService<CoreDbContext>().CostCodes
            .AsNoTracking()
            .SingleAsync(c => c.Code == GoldenData.PlumbingSubcontractCostCode)).Id;

        Assert.True((await workPackages.SetCostCodesAsync(
            plumbingWp.Id,
            actor,
            new SetWorkPackageCostCodesRequest([costCodeId], costCodeId))).IsSuccess);

        Assert.True((await projects.ActivateAsync(
            project.Id,
            actor,
            new ActivateProjectRequest(new DateOnly(2026, 1, 1), "RPT-202 test setup", Override: true),
            mayOverrideBlockers: true)).IsSuccess);

        await OutboxDrain.RunAsync(fixture.Factory.Services);
        return (project.Id, plumbingWp.Id, costCodeId);
    }

    private async Task AddMembersAsync(Guid tenantId, Guid projectId, Guid adminId, params Guid[] userIds)
    {
        foreach (var userId in userIds)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
                .BeginScope(TenantId.From(tenantId));
            var members = scope.ServiceProvider.GetRequiredService<IProjectMembershipService>();
            var added = await members.AddMemberAsync(
                tenantId,
                projectId,
                adminId,
                new AddProjectMemberRequest(userId));
            Assert.True(added.IsSuccess, added.IsFailure ? added.Error.Code : string.Empty);
        }
    }

    private async Task ApprovePlumbingBudgetAsync(
        HttpClient engineer,
        HttpClient owner,
        Guid projectId,
        Guid plumbingWpId,
        Guid costCodeId)
    {
        var draft = await SendAsync<BudgetDto>(
            engineer,
            HttpMethod.Post,
            "/api/v1/cost/budgets",
            new CreateBudgetRequest(projectId));

        await SendAsync<BudgetDto>(
            engineer,
            HttpMethod.Put,
            $"/api/v1/cost/budgets/{draft.Id}/lines",
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(plumbingWpId, costCodeId, 0m, 0m, GoldenData.PlumbingBac, 0m, 0m)]),
            $"\"{draft.RowVersion}\"");

        var submitted = await SendAsync<BudgetDto>(
            engineer,
            HttpMethod.Post,
            $"/api/v1/cost/budgets/{draft.Id}/submit",
            null);

        var instanceUrl = $"/api/v1/platform/approvals/instances/{submitted.ApprovalInstanceId}";
        var instance = await owner.GetFromJsonAsync<ApprovalInstanceDto>(instanceUrl);
        await SendAsync<object>(
            owner,
            HttpMethod.Post,
            $"{instanceUrl}/approve",
            new ApprovalDecisionRequest("approve RPT-202 budget"),
            $"\"{instance!.RowVersion}\"");

        await OutboxDrain.RunAsync(fixture.Factory.Services);
    }

    private async Task SetupHalfwayBaselineAndFortyPctProgressAsync(
        HttpClient manager,
        HttpClient superintendent,
        Guid projectId,
        Guid plumbingWpId,
        DateOnly today)
    {
        var start = StartForTenthWorkingDay(today);
        var schedule = await SendAsync<ScheduleDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/projects/{projectId}/schedule",
            new CreateScheduleRequest("RPT-202 Schedule", start, today));

        var actA = await AddTaskAsync(manager, schedule.Id, plumbingWpId, "A", 10);
        var actB = await AddTaskAsync(manager, schedule.Id, plumbingWpId, "B", 10);

        using (var schedResp = await manager.GetAsync($"{PlanningApi}/schedules/{schedule.Id}"))
        {
            await SendAsync<ActivityDependencyDto>(
                manager,
                HttpMethod.Post,
                $"{PlanningApi}/activities/{actB}/dependencies",
                new CreateDependencyRequest(actA, "fs", 0),
                schedResp.Headers.ETag!.ToString());
        }

        using (var schedResp = await manager.GetAsync($"{PlanningApi}/schedules/{schedule.Id}"))
        {
            await SendAsync<ScheduleDto>(
                manager,
                HttpMethod.Post,
                $"{PlanningApi}/schedules/{schedule.Id}/calculate",
                null,
                schedResp.Headers.ETag!.ToString());
        }

        var baseline = await SendAsync<BaselineDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/projects/{projectId}/baselines",
            new CreateBaselineRequest("Baseline 1"));

        await SendAsync<BaselineDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/baselines/{baseline.Id}/approve",
            new ApproveBaselineRequest(),
            ETagHelper.ToETag(unchecked((uint)baseline.RowVersion)));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var stages = await SendAsync<List<WorkPackageStageDto>>(
            manager,
            HttpMethod.Put,
            $"{PlanningApi}/work-packages/{plumbingWpId}/stages?projectId={projectId}",
            new ConfigureWorkPackageStagesInput([new WorkPackageStageInput("Rough-in", 100)]));

        foreach (var activityId in new[] { actA, actB })
        {
            var entry = await SendAsync<ProgressEntryDto>(
                superintendent,
                HttpMethod.Post,
                $"{PlanningApi}/progress-entries",
                new CreateProgressEntryInput(
                    activityId,
                    today,
                    null,
                    null,
                    null,
                    [new StageProgressInput(stages[0].Id, 40)]));

            await SendAsync<ProgressEntryDto>(
                manager,
                HttpMethod.Post,
                $"{PlanningApi}/progress-entries/{entry.Id}/verify",
                new VerifyProgressEntryInput(null),
                ETagHelper.ToETag(entry.RowVersion));
        }

        await OutboxDrain.RunAsync(fixture.Factory.Services);
    }

    private async Task PostAccruedCostAsync(
        Guid tenantId,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId,
        decimal amount,
        DateOnly postingDate)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));
        var costDb = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        var writer = scope.ServiceProvider.GetRequiredService<ILedgerWriter>();
        var sourceId = Guid.NewGuid();

        await using var tx = await costDb.Database.BeginTransactionAsync();
        await writer.PostAsync(
        [
            new LedgerEntryDraft(
                projectId,
                workPackageId,
                costCodeId,
                "subcontract",
                CostMeasure.Accrued,
                EntryKind.Accrual,
                amount,
                GoldenData.Currency,
                FxRate: null,
                VatAmountBase: 0m,
                PostingDate: postingDate,
                SourceType: "goods_receipt",
                SourceId: sourceId,
                SourceLineId: null,
                SourceVersion: 1,
                PostingKey: $"grn:{sourceId:N}:accrued:1")
        ]);
        await tx.CommitAsync();
    }

    private async Task<Guid> RequestApprovalAsync(
        Guid tenantId,
        Guid requesterId,
        Guid projectId,
        decimal amount)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));
        var approvals = scope.ServiceProvider.GetRequiredService<IApprovalService>();
        var created = await approvals.RequestAsync(
            new CreateApprovalRequestRequest(
                PurchaseOrderRecordType,
                Guid.NewGuid(),
                projectId,
                amount,
                GoldenData.Currency,
                Trade: null,
                Context: null,
                RecordVersion: null),
            requesterId);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : string.Empty);
        return created.Value.Id;
    }

    private async Task SetApprovalAgeDaysAsync(Guid instanceId, int days)
    {
        await using var admin = new NpgsqlConnection(fixture.AdminConnectionString);
        await admin.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE platform.approval_instances SET requested_at = now() - make_interval(days => @days) WHERE id = @id;",
            admin);
        cmd.Parameters.AddWithValue("days", days);
        cmd.Parameters.AddWithValue("id", instanceId);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    private async Task<JobRun> RunExceptionJobAsync(Guid tenantId)
    {
        var runner = fixture.Factory.Services.GetRequiredService<JobRunner>();
        var catalog = fixture.Factory.Services.GetRequiredService<JobCatalog>();
        var job = catalog.Jobs.Single(j => j.JobName == ExceptionEvaluationJob.Name);
        return await runner.RunAsync(job, TenantId.From(tenantId));
    }

    private async Task EvaluateProjectAsync(Guid tenantId, Guid projectId, DateOnly asOf)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));
        await scope.ServiceProvider.GetRequiredService<IExceptionEngine>()
            .EvaluateProjectAsync(projectId, asOf);
    }

    private async Task SetTenantSpiRuleAsync(Guid tenantId, Guid actorId, decimal threshold1)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));
        var result = await scope.ServiceProvider.GetRequiredService<IExceptionService>()
            .SetTenantRuleAsync(ExceptionRuleCodes.TradeSpiLow, true, threshold1, 0.70m, actorId);
        Assert.True(result.IsSuccess);
    }

    private async Task<(long Rules, long Overrides, long Exceptions)> CountExceptionTablesAsAppRoleAsync(Guid tenantId)
    {
        var builder = new NpgsqlConnectionStringBuilder(fixture.AdminConnectionString)
        {
            Username = "app",
            Password = "app_dev_pw"
        };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var setTenant = new NpgsqlCommand(
                         "SELECT set_config('app.tenant_id', @tenant, true);",
                         connection,
                         transaction))
        {
            setTenant.Parameters.AddWithValue("tenant", tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var cmd = new NpgsqlCommand(
            """
            SELECT
                (SELECT count(*) FROM reporting.exception_rules),
                (SELECT count(*) FROM reporting.exception_rule_overrides),
                (SELECT count(*) FROM reporting.rm_exceptions);
            """,
            connection,
            transaction);
        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2));
    }

    private async Task AssertNoUndispatchedOutboxEventsAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT coalesce(string_agg(DISTINCT type, ', '), '') FROM platform.outbox WHERE dispatched_at IS NULL;",
            connection);
        var pending = (string)(await command.ExecuteScalarAsync())!;
        Assert.Equal(string.Empty, pending);
    }

    private static DateOnly StartForTenthWorkingDay(DateOnly today)
    {
        var cursor = today;
        var count = 0;
        while (true)
        {
            if (cursor.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday))
            {
                count++;
                if (count == 10)
                {
                    return cursor;
                }
            }

            cursor = cursor.AddDays(-1);
        }
    }

    private static async Task<Guid> AddTaskAsync(
        HttpClient client,
        Guid scheduleId,
        Guid workPackageId,
        string code,
        int durationDays)
    {
        var schedule = await client.GetFromJsonAsync<ScheduleDto>($"{PlanningApi}/schedules/{scheduleId}");
        var request = new CreateActivityRequest(
            code,
            code,
            null,
            $"Task {code}",
            "task",
            durationDays,
            WorkPackageId: workPackageId,
            PlannedQuantity: 100,
            UnitCode: "m2");
        var activity = await SendAsync<ActivityDto>(
            client,
            HttpMethod.Post,
            $"{PlanningApi}/schedules/{scheduleId}/activities",
            request,
            $"\"{schedule!.RowVersion}\"");
        return activity.Id;
    }

    private static async Task<HttpResponseMessage> RequestAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? ifMatch = null)
    {
        using var message = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            message.Content = JsonContent.Create(body, body.GetType());
        }

        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (ifMatch is not null)
        {
            message.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(message);
    }

    private static async Task<HttpStatusCode> StatusAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch);
        return response.StatusCode;
    }

    private static async Task<T> SendAsync<T>(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? ifMatch = null)
    {
        using var response = await RequestAsync(client, method, url, body, ifMatch);
        Assert.True(
            response.IsSuccessStatusCode,
            $"{method} {url} -> {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return typeof(T) == typeof(object)
            ? default!
            : (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
