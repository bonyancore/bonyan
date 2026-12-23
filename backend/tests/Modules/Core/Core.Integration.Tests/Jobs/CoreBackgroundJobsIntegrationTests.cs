using Construction.Core.Contracts;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Jobs;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests.Jobs;

[Trait("Category", "Integration")]
public sealed class CoreBackgroundJobsIntegrationTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    ["Jwt:SigningKey"] = "integration-test-signing-key-at-least-32-chars",
                    ["Jwt:Issuer"] = "construction-connect-test",
                    ["Jwt:Audience"] = "construction-connect-test",
                    ["Security:EncryptionKey"] = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="
                });
            });
        });
    }

    [DockerFact]
    public void AllThreeCoreJobs_AreRegisteredInDI_WithValidMetadata()
    {
        using var factory = CreateFactory();
        var coreJobs = factory.Services.GetServices<IJob>()
            .Where(j => j.ModuleCode == ModuleInfo.Code)
            .ToDictionary(j => j.JobName, StringComparer.Ordinal);

        Assert.True(coreJobs.ContainsKey(CoreReadinessRefreshJob.Name));
        Assert.True(coreJobs.ContainsKey(CorePartyQualificationExpiryJob.Name));
        Assert.True(coreJobs.ContainsKey(CoreDuplicateScanJob.Name));

        Assert.All(coreJobs.Values, job =>
        {
            Assert.True(JobQueues.IsKnown(job.Queue));
            if (job.JobName != CoreSeedApplyJob.Name)
            {
                Assert.False(string.IsNullOrWhiteSpace(job.Cron));
            }
        });
    }

    [DockerFact]
    public async Task ReadinessRefreshJob_ReevaluatesSetupProject_InRealPostgres()
    {
        using var factory = CreateFactory();
        var (tenantId, userId, _) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.ProjectManage);

        var tenant = TenantId.From(tenantId);
        var clock = factory.Services.GetRequiredService<IClock>();
        var now = clock.UtcNow;

        Guid projectId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var client = Party.Create(
                Guid.CreateVersion7(), tenant, "PTY-" + Guid.NewGuid().ToString("N")[..6],
                PartyKind.Company, "readiness client", "EG", requiresReview: false, nameAr: "عميل");
            client.Roles.Add(PartyRole.Create(
                Guid.CreateVersion7(), tenant, client.Id, PartyRoleType.Client, qualificationEnabled: false));
            db.Parties.Add(client);

            var project = Project.Create(
                Guid.CreateVersion7(), tenant, "PRJ-" + Guid.NewGuid().ToString("N")[..6],
                "مشروع جاهزية", ProjectType.Commercial, "EGP",
                clientPartyId: client.Id,
                plannedStartDate: new DateOnly(2026, 1, 1),
                plannedEndDate: new DateOnly(2026, 12, 31));
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;
        }

        var job = factory.Services.GetServices<IJob>()
            .Single(j => j.JobName == CoreReadinessRefreshJob.Name);
        await job.RunAsync(new JobContext(tenant, Guid.CreateVersion7(), clock, "UTC"), CancellationToken.None);

        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var tenantSetter = verifyScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenant);
            var db = verifyScope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var checks = await db.ProjectReadinessChecks
                .Where(c => c.ProjectId == projectId)
                .ToListAsync();
            Assert.NotEmpty(checks);
            Assert.All(checks, c => Assert.True(c.EvaluatedAt >= now.AddMinutes(-1)));
        }
    }

    [DockerFact]
    public async Task PartyQualificationExpiryJob_ExpiresPastDueAndQueuesRealNotification()
    {
        using var factory = CreateFactory();
        var (tenantId, userId, _) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.PartyManage);

        var tenant = TenantId.From(tenantId);
        var clock = factory.Services.GetRequiredService<IClock>();
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        await using (var platScope = factory.Services.CreateAsyncScope())
        {
            var platSetter = platScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = platSetter.BeginScope(tenant);
            var platDb = platScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            await platDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.users SET status = 'active' WHERE id = {userId};");
        }

        Guid expiredPartyId;
        Guid expiringPartyId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var expiredParty = Party.Create(
                Guid.CreateVersion7(), tenant, "PTY-EXP-" + Guid.NewGuid().ToString("N")[..5],
                PartyKind.Company, "expired supplier", "EG", requiresReview: false, nameAr: "مورد منتهي");
            var expiredRole = PartyRole.Create(
                Guid.CreateVersion7(), tenant, expiredParty.Id, PartyRoleType.Supplier, true);
            expiredRole.SetQualification(
                QualificationStatus.Approved, today.AddDays(-3), now.AddMonths(-6), userId);
            expiredParty.Roles.Add(expiredRole);

            var expiringParty = Party.Create(
                Guid.CreateVersion7(), tenant, "PTY-WARN-" + Guid.NewGuid().ToString("N")[..5],
                PartyKind.Company, "expiring supplier", "EG", requiresReview: false, nameAr: "مورد قريب الانتهاء");
            var expiringRole = PartyRole.Create(
                Guid.CreateVersion7(), tenant, expiringParty.Id, PartyRoleType.Supplier, true);
            expiringRole.SetQualification(
                QualificationStatus.Conditional, today.AddDays(10), now.AddMonths(-3), userId);
            expiringParty.Roles.Add(expiringRole);

            db.Parties.AddRange(expiredParty, expiringParty);
            await db.SaveChangesAsync();
            expiredPartyId = expiredParty.Id;
            expiringPartyId = expiringParty.Id;
        }

        var job = factory.Services.GetServices<IJob>()
            .Single(j => j.JobName == CorePartyQualificationExpiryJob.Name);
        await job.RunAsync(new JobContext(tenant, Guid.CreateVersion7(), clock, "UTC"), CancellationToken.None);

        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var tenantSetter = verifyScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenant);
            var coreDb = verifyScope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var platformDb = verifyScope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            var refreshedExpired = await coreDb.PartyRoles
                .SingleAsync(r => r.PartyId == expiredPartyId);
            Assert.Equal(QualificationStatus.Expired, refreshedExpired.QualificationStatus);

            var expiredIdText = expiredPartyId.ToString();
            var outboxMessages = await coreDb.Set<Construction.Persistence.OutboxMessage>()
                .Where(m => m.TenantId == tenantId && m.Type == "core.party.updated.v1")
                .ToListAsync();
            var outboxRow = outboxMessages.SingleOrDefault(m => m.Payload.Contains(expiredIdText, StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(outboxRow);

            var notifCount = await platformDb.Database
                .SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value"
                    FROM platform.notifications
                    WHERE tenant_id = {tenantId}
                      AND template_code = {CorePartyQualificationExpiryJob.TemplateExpiring}
                      AND entity_id = {expiringPartyId}
                    """)
                .SingleAsync();
            Assert.Equal(1, notifCount);
        }
    }

    [DockerFact]
    public async Task DuplicateScanJob_DetectsDuplicatesAndQueuesRealNotification()
    {
        using var factory = CreateFactory();
        var (tenantId, userId, _) = await CoreEndToEndHttpTests.SeedTenantUserAsync(
            factory.Services, CorePermissions.PartyMerge);

        var tenant = TenantId.From(tenantId);
        var clock = factory.Services.GetRequiredService<IClock>();

        await using (var platScope = factory.Services.CreateAsyncScope())
        {
            var platSetter = platScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = platSetter.BeginScope(tenant);
            var platDb = platScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            await platDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.users SET status = 'active' WHERE id = {userId};");
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

            var p1 = Party.Create(
                Guid.CreateVersion7(), tenant, "PTY-D1-" + Guid.NewGuid().ToString("N")[..5],
                PartyKind.Company, "al nasr supplies", "EG", requiresReview: false, nameAr: "شركة النصر للتوريدات");
            var p2 = Party.Create(
                Guid.CreateVersion7(), tenant, "PTY-D2-" + Guid.NewGuid().ToString("N")[..5],
                PartyKind.Company, "al nasr supplies", "EG", requiresReview: false, nameAr: "النصر للتوريدات");

            db.Parties.AddRange(p1, p2);
            await db.SaveChangesAsync();
        }

        var job = factory.Services.GetServices<IJob>()
            .Single(j => j.JobName == CoreDuplicateScanJob.Name);
        await job.RunAsync(new JobContext(tenant, Guid.CreateVersion7(), clock, "UTC"), CancellationToken.None);

        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var tenantSetter = verifyScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenant);
            var coreDb = verifyScope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var platformDb = verifyScope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            var candidates = await coreDb.PartyDuplicateCandidates.ToListAsync();
            Assert.NotEmpty(candidates);

            var notifCount = await platformDb.Database
                .SqlQuery<int>($"""
                    SELECT count(*)::int AS "Value"
                    FROM platform.notifications
                    WHERE tenant_id = {tenantId}
                      AND template_code = {CoreDuplicateScanJob.TemplateSuggestions}
                    """)
                .SingleAsync();
            Assert.Equal(1, notifCount);
        }
    }
}
