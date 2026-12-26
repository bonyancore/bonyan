using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.EarnedValue;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Core.Domain.Ledger;
using Construction.Cost.Core.Domain.Periods;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cost.Integration.Tests.Http;

/// <summary>
/// CST-207 / CST-222: Verifies on real PostgreSQL that every one of the 28 Cost.Api routes enforces
/// <c>IProjectContext</c> membership checks: a user who belongs only to Project A receives 403/404 when
/// targeting Project B's IDs or resources, while Project A reads succeed.
/// </summary>
public sealed class CostProjectAccessHttpTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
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
    public async Task UserInProjectAOnly_IsRefusedOnEveryCostRouteTargetingProjectB()
    {
        await using var factory = CreateFactory();
        var seeded = await SeedAsync(factory.Services);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seeded.Token);

        // Sanity check: Project A read routes succeed.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/budgets?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/budgets/{seeded.BudgetA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/periods?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/periods/{seeded.PeriodA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/earned-value/snapshots?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/earned-value/snapshots/{seeded.SnapshotA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/ledger/summary?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/ledger/unallocated?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/posting-suspense?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/financials/work-packages?projectId={seeded.ProjectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cost/financials/cost-codes?projectId={seeded.ProjectA}")).StatusCode);

        // Unfiltered ledger list returns only Project A (never Project B).
        var unfiltered = await client.GetAsync("/api/v1/cost/ledger");
        Assert.Equal(HttpStatusCode.OK, unfiltered.StatusCode);
        var unfilteredBody = await unfiltered.Content.ReadAsStringAsync();
        Assert.DoesNotContain(seeded.ProjectB.ToString(), unfilteredBody, StringComparison.OrdinalIgnoreCase);

        // Every one of the 28 Cost.Api routes targeting Project B must return 403 or 404.
        var projectBRoutes = new (HttpMethod Method, string Path, HttpContent? Body, string? IfMatch)[]
        {
            // BudgetEndpoints (8)
            (HttpMethod.Get, $"/api/v1/cost/budgets?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/budgets/{seeded.BudgetB}", null, null),
            (HttpMethod.Post, "/api/v1/cost/budgets", JsonContent.Create(new CreateBudgetRequest(seeded.ProjectB)), null),
            (HttpMethod.Post, $"/api/v1/cost/budgets/{seeded.BudgetB}/versions", JsonContent.Create(new CreateBudgetRequest(seeded.ProjectB, seeded.BudgetB, "reason")), null),
            (HttpMethod.Put, $"/api/v1/cost/budgets/{seeded.BudgetB}/lines", JsonContent.Create(new BulkBudgetLinesRequest([])), "\"0\""),
            (HttpMethod.Delete, $"/api/v1/cost/budgets/{seeded.BudgetB}/lines/{Guid.NewGuid()}", null, "\"0\""),
            (HttpMethod.Post, $"/api/v1/cost/budgets/{seeded.BudgetB}/submit", null, null),
            (HttpMethod.Post, $"/api/v1/cost/budgets/{seeded.BudgetB}/cancel", null, "\"0\""),

            // EarnedValueEndpoints (5)
            (HttpMethod.Get, $"/api/v1/cost/earned-value?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/earned-value/s-curve?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Post, "/api/v1/cost/earned-value/snapshots", JsonContent.Create(new EarnedValueQuery(seeded.ProjectB, new DateOnly(2026, 12, 1))), null),
            (HttpMethod.Get, $"/api/v1/cost/earned-value/snapshots/{seeded.SnapshotB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/earned-value/snapshots?projectId={seeded.ProjectB}", null, null),

            // FinancialsEndpoints (2)
            (HttpMethod.Get, $"/api/v1/cost/financials/work-packages?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/financials/cost-codes?projectId={seeded.ProjectB}", null, null),

            // LedgerEndpoints (5)
            (HttpMethod.Get, $"/api/v1/cost/ledger?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/ledger/summary?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/ledger/unallocated?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Post, "/api/v1/cost/ledger/manual-accruals", JsonContent.Create(new ManualAccrualRequest(
                seeded.ProjectB, null, null, 100m, "SAR", null, new DateOnly(2026, 12, 10), "test")), null),
            (HttpMethod.Post, $"/api/v1/cost/ledger/{seeded.EntryB}/reclassify", JsonContent.Create(new ReclassifyEntryRequest(
                null, null, "reclass")), null),

            // PeriodEndpoints (6)
            (HttpMethod.Get, $"/api/v1/cost/periods?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Get, $"/api/v1/cost/periods/{seeded.PeriodB}", null, null),
            (HttpMethod.Post, "/api/v1/cost/periods", JsonContent.Create(new CreatePeriodRequest(seeded.ProjectB, 2026, 12)), null),
            (HttpMethod.Post, $"/api/v1/cost/periods/{seeded.PeriodB}/prepare", null, null),
            (HttpMethod.Post, $"/api/v1/cost/periods/{seeded.PeriodB}/close", null, "\"0\""),
            (HttpMethod.Post, $"/api/v1/cost/periods/{seeded.PeriodB}/reopen", JsonContent.Create(new ReopenPeriodRequest("reason")), "\"0\""),

            // PostingSuspenseEndpoints (2)
            (HttpMethod.Get, $"/api/v1/cost/posting-suspense?projectId={seeded.ProjectB}", null, null),
            (HttpMethod.Post, $"/api/v1/cost/posting-suspense/{seeded.SuspenseB}/replay", JsonContent.Create(new ReplaySuspenseRequest("roll_forward", seeded.PeriodB)), null)
        };

        Assert.Equal(28, projectBRoutes.Length);

        foreach (var (method, path, body, ifMatch) in projectBRoutes)
        {
            using var req = new HttpRequestMessage(method, path) { Content = body };
            if (method == HttpMethod.Post || method == HttpMethod.Put)
            {
                req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            }
            if (ifMatch is not null)
            {
                req.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            }

            var resp = await client.SendAsync(req);
            Assert.True(
                resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
                $"{method} {path} returned {(int)resp.StatusCode}, expected 403 or 404");
        }
    }

    private async Task<SeededData> SeedAsync(IServiceProvider services)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var projectA = await SeedProjectAsync(tenantIdVo);
        var projectB = await SeedProjectAsync(tenantIdVo);

        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tenant = Tenant.Create(tenantId, "t-" + tenantId.ToString("N")[..8], "شركة", "Company", "growth");
            tenant.Activate();
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
        }

        using (var scope = services.CreateScope())
        {
            var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var tenantScope = setter.BeginScope(tenantIdVo);
            var provisioned = await scope.ServiceProvider
                .GetRequiredService<ITenantRoleProvisioner>()
                .ProvisionTenantAsync(tenantId);
            Assert.NotNull(provisioned);
        }

        using (var scope = services.CreateScope())
        {
            var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var tenantScope = setter.BeginScope(tenantIdVo);
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
            user.SetPassword("hashed_pw", now);
            db.Users.Add(user);

            // finance_controller holds cost.* permissions including budget/period/ledger (no view_all assumed).
            var role = await db.Roles.FirstAsync(r => r.TenantId == tenantIdVo && r.Code == "finance_controller");
            db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));

            // Member of Project A ONLY (never Project B).
            db.ProjectMembers.Add(ProjectMember.Create(
                Guid.NewGuid(), tenantIdVo, projectA, userId, null, null, null, userId, now));

            await db.SaveChangesAsync();
        }

        using (var entitlementScope = services.CreateScope())
        {
            entitlementScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantIdVo);
            await entitlementScope.ServiceProvider
                .GetRequiredService<IEntitlementManagementService>()
                .GrantOrUpdateAsync(new GrantOrUpdateEntitlementCommand(
                    tenantId, "cost", EntitlementSource.Plan, "growth",
                    EntitlementStatus.Active, DateOnly.FromDateTime(now.UtcDateTime), null));
        }

        var costA = await SeedCostResourcesAsync(tenantIdVo, projectA, userId, now);
        var costB = await SeedCostResourcesAsync(tenantIdVo, projectB, userId, now);

        using var tokenScope = services.CreateScope();
        var token = tokenScope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId), tenantIdVo, $"u-{userId:N}@acme.test",
            roles: ["finance_controller"], permissions: Array.Empty<string>());

        return new SeededData(
            token, projectA, projectB,
            costA.BudgetId, costB.BudgetId,
            costA.PeriodId, costB.PeriodId,
            costA.SnapshotId, costB.SnapshotId,
            costB.EntryId, costB.SuspenseId);
    }

    private async Task<Guid> SeedProjectAsync(TenantId tenant)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(fixture.AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);
        var partyId = Guid.CreateVersion7();
        db.Parties.Add(Party.Create(partyId, tenant, "PTY-" + partyId.ToString("N")[^8..],
            PartyKind.Company, "client party", "EG", false, "طرف", "Client"));
        var projectId = Guid.CreateVersion7();
        db.Projects.Add(Project.Create(projectId, tenant, "PRJ-" + projectId.ToString("N")[^8..],
            "مشروع", ProjectType.Commercial, "SAR", "Project", partyId,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
        await db.SaveChangesAsync();
        return projectId;
    }

    private async Task<(Guid BudgetId, Guid PeriodId, Guid SnapshotId, Guid EntryId, Guid SuspenseId)>
        SeedCostResourcesAsync(TenantId tenant, Guid projectId, Guid actorId, DateTimeOffset now)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);
        var options = new DbContextOptionsBuilder<CostDbContext>()
            .UseNpgsql(fixture.AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CostDbContext(options, tenantContext);

        var budgetId = Guid.CreateVersion7();
        var budget = CostBudget.CreateDraft(budgetId, tenant, projectId, "SAR");
        budget.CreatedBy = actorId;
        budget.UpdatedBy = actorId;
        budget.CreatedAt = now.UtcDateTime;
        budget.UpdatedAt = now.UtcDateTime;
        db.Budgets.Add(budget);

        var periodId = Guid.CreateVersion7();
        var period = CostPeriod.Create(periodId, tenant, projectId, PeriodKey.FromYearMonth(2026, 12));
        period.CreatedBy = actorId;
        period.UpdatedBy = actorId;
        period.CreatedAt = now.UtcDateTime;
        period.UpdatedAt = now.UtcDateTime;
        db.Periods.Add(period);

        var snapshotId = Guid.CreateVersion7();
        var ev = EarnedValueProjection.Calculate(10_000m, null, 40m, 4_000m);
        db.EarnedValueSnapshots.Add(EarnedValueSnapshot.Create(
            snapshotId, tenant, projectId, null, new DateOnly(2026, 12, 1),
            budgetId, 1, 10_000m, 40m, 4_000m, ev, null, null, now, null));

        var entryDraft = new LedgerEntryDraft(
            projectId, null, null, null, CostMeasure.Accrued, EntryKind.ManualAccrual,
            100m, "SAR", 1m, 0m, new DateOnly(2026, 12, 10),
            "manual_accrual", Guid.CreateVersion7(), null, 1,
            $"seed:{projectId:N}:{Guid.NewGuid():N}", Reason: "seed");
        var entryId = Guid.CreateVersion7();
        db.Entries.Add(CostEntry.Create(entryId, tenant, entryDraft, periodId, 1m, now, false, null));

        var suspenseDraft = entryDraft with { PostingKey = $"susp:{projectId:N}:{Guid.NewGuid():N}" };
        var suspenseId = Guid.CreateVersion7();
        db.PostingSuspenses.Add(PostingSuspense.Park(suspenseId, tenant, suspenseDraft, periodId, now));

        await db.SaveChangesAsync();
        return (budgetId, periodId, snapshotId, entryId, suspenseId);
    }

    private sealed record SeededData(
        string Token,
        Guid ProjectA,
        Guid ProjectB,
        Guid BudgetA,
        Guid BudgetB,
        Guid PeriodA,
        Guid PeriodB,
        Guid SnapshotA,
        Guid SnapshotB,
        Guid EntryB,
        Guid SuspenseB);
}
