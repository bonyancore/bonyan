using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Integration.Tests.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class WorkPackageIntegrationTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private CoreDbContext CreateDbContext(ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CoreDbContext(options, tenantContext);
    }

    private static async Task<Project> SeedSetupProjectAsync(CoreDbContext db, TenantId tenantId)
    {
        var clientParty = TestParties.New(tenantId);
        db.Parties.Add(clientParty);
        await db.SaveChangesAsync();
        var code = $"PRJ-WP-{Guid.NewGuid():N}"[..16];
        var project = Project.Create(
            Guid.NewGuid(),
            tenantId,
            code,
            "مشروع تكامل تجريبي",
            ProjectType.Infrastructure,
            "USD",
            clientPartyId: clientParty.Id,
            plannedStartDate: DateOnly.FromDateTime(DateTime.Today),
            plannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));
        project.CreatedAt = DateTime.UtcNow;
        project.UpdatedAt = DateTime.UtcNow;

        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    /// <summary>
    /// COR-104 added a foreign key from work_packages.zone_id to core.zones, so a work package
    /// that names a zone must name one that exists. Tests that exercise the zone path seed a real
    /// zone instead of passing an arbitrary Guid.
    /// </summary>
    private static async Task<ProjectZone> SeedSetupZoneAsync(
        CoreDbContext db, TenantId tenantId, Guid projectId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var zone = ProjectZone.Create(
            Guid.NewGuid(),
            tenantId,
            projectId,
            $"Z{suffix}",
            "منطقة تكامل تجريبي",
            ZoneType.Building,
            path: $"/Z{suffix}",
            depth: 1,
            sortOrder: 1,
            nameEn: "Integration Test Zone",
            levelNo: 0,
            grossAreaM2: 100.0000m);
        zone.CreatedAt = DateTime.UtcNow;
        zone.UpdatedAt = DateTime.UtcNow;

        db.Zones.Add(zone);
        await db.SaveChangesAsync();
        return zone;
    }

    [DockerFact]
    public async Task CreateWorkPackage_IntegrationTest()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var clock = new TestClock();
        var project = await SeedSetupProjectAsync(dbContext, tenantContext.Current);
        var zone = await SeedSetupZoneAsync(dbContext, tenantContext.Current, project.Id);

        // The default unit must exist (COR-105); seed the unit the request refers to.
        var unit = Construction.Core.Core.Domain.Units.Unit.Create(
            Guid.NewGuid(), tenantContext.Current, "m2", "متر مربع", "Square metre", "area", 1);
        unit.CreatedAt = DateTime.UtcNow;
        unit.UpdatedAt = DateTime.UtcNow;
        dbContext.Units.Add(unit);
        await dbContext.SaveChangesAsync();

        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: project.Id,
            TradeId: await TestTrades.AddAsync(dbContext, tenantContext.Current),
            NameAr: "بند أعمال تكامل تجريبي",
            NameEn: "Integration Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true,
            ZoneId: zone.Id,
            ParentId: null,
            DefaultUnitCode: "M2",
            ResponsibleUserId: Guid.NewGuid());

        var service = new WorkPackageService(dbContext, outbox, clock, tenantContext);

        var result = await service.CreateAsync(actorId, request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("بند أعمال تكامل تجريبي", result.Value.NameAr);
        Assert.Equal("Integration Test Work Package", result.Value.NameEn);
        Assert.Equal("quantity", result.Value.ProgressMethod);
        Assert.True(result.Value.IsTimeRelated);

        var savedWorkPackage = await dbContext.WorkPackages
            .FirstOrDefaultAsync(wp => wp.Id == result.Value.Id);

        Assert.NotNull(savedWorkPackage);
        Assert.Equal(result.Value.Code, savedWorkPackage.Code);
        Assert.Equal(result.Value.NameAr, savedWorkPackage.NameAr);
        Assert.Equal(zone.Id, savedWorkPackage.ZoneId);

        var workPackageEvent = outbox.PublishedEvents
            .OfType<WorkPackageCreatedV1>()
            .FirstOrDefault(e => e.WorkPackageId == result.Value.Id);

        Assert.NotNull(workPackageEvent);
        Assert.Equal(result.Value.Code, workPackageEvent.Code);
        Assert.Equal(result.Value.NameAr, workPackageEvent.NameAr);
    }

    [DockerFact]
    public async Task GetWorkPackage_IntegrationTest()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var clock = new TestClock();
        var project = await SeedSetupProjectAsync(dbContext, tenantContext.Current);

        var actorId = Guid.NewGuid();
        var createRequest = new CreateWorkPackageRequest(
            ProjectId: project.Id,
            TradeId: await TestTrades.AddAsync(dbContext, tenantContext.Current),
            NameAr: "بند أعمال للاسترجاع",
            NameEn: "Work Package for Retrieval",
            ProgressMethod: "stage",
            IsTimeRelated: false);

        var service = new WorkPackageService(dbContext, outbox, clock, tenantContext);

        var createResult = await service.CreateAsync(actorId, createRequest);
        Assert.True(createResult.IsSuccess);

        var getResult = await service.GetAsync(createResult.Value.Id);

        Assert.True(getResult.IsSuccess);
        Assert.NotNull(getResult.Value);
        Assert.Equal(createResult.Value.Id, getResult.Value.Id);
        Assert.Equal(createResult.Value.Code, getResult.Value.Code);
        Assert.Equal("بند أعمال للاسترجاع", getResult.Value.NameAr);
        Assert.Equal("stage", getResult.Value.ProgressMethod);
        Assert.False(getResult.Value.IsTimeRelated);
    }

    [DockerFact]
    public async Task WorkPackageLifecycle_IntegrationTest()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var clock = new TestClock();
        var project = await SeedSetupProjectAsync(dbContext, tenantContext.Current);

        var actorId = Guid.NewGuid();
        var createRequest = new CreateWorkPackageRequest(
            ProjectId: project.Id,
            TradeId: await TestTrades.AddAsync(dbContext, tenantContext.Current),
            NameAr: "بند أعمال لدورة الحياة",
            NameEn: "Lifecycle Work Package",
            ProgressMethod: "milestone",
            IsTimeRelated: true);

        var service = new WorkPackageService(dbContext, outbox, clock, tenantContext);

        var createResult = await service.CreateAsync(actorId, createRequest);
        Assert.True(createResult.IsSuccess);
        Assert.Equal("planned", createResult.Value.Status);

        var activateResult = await service.ActivateAsync(createResult.Value.Id);
        Assert.True(activateResult.IsSuccess);
        Assert.Equal("active", activateResult.Value.Status);

        var holdResult = await service.HoldAsync(createResult.Value.Id, "توقيف للتعديل");
        Assert.True(holdResult.IsSuccess);
        Assert.Equal("on_hold", holdResult.Value.Status);

        var resumeResult = await service.ResumeAsync(createResult.Value.Id);
        Assert.True(resumeResult.IsSuccess);
        Assert.Equal("active", resumeResult.Value.Status);

        var completeResult = await service.CompleteAsync(createResult.Value.Id);
        Assert.True(completeResult.IsSuccess);
        Assert.Equal("completed", completeResult.Value.Status);

        var finalWorkPackage = await dbContext.WorkPackages
            .FirstAsync(wp => wp.Id == createResult.Value.Id);

        Assert.Equal("completed", finalWorkPackage.Status.ToString().ToLowerInvariant());
    }

    [DockerFact]
    public async Task CreateWorkPackage_InvalidProject_ReturnsError()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var clock = new TestClock();

        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: await TestTrades.AddAsync(dbContext, tenantContext.Current),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        var service = new WorkPackageService(dbContext, outbox, clock, tenantContext);

        var result = await service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_not_found", result.Error.Code);
    }

    [DockerFact]
    public async Task CreateWorkPackage_ValidationErrors_IntegrationTest()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var clock = new TestClock();

        var actorId = Guid.NewGuid();
        var request1 = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: await TestTrades.AddAsync(dbContext, tenantContext.Current),
            NameAr: "",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        var service = new WorkPackageService(dbContext, outbox, clock, tenantContext);

        var result1 = await service.CreateAsync(actorId, request1);
        Assert.True(result1.IsFailure);
        Assert.Equal("core.work_package_name_required", result1.Error.Code);

        var request2 = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: await TestTrades.AddAsync(dbContext, tenantContext.Current),
            NameAr: "بند أعمال تجريبي",
            NameEn: "",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        var result2 = await service.CreateAsync(actorId, request2);
        Assert.True(result2.IsFailure);
    }
}
