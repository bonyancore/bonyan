using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Integration.Tests.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class ReferenceUsageGuardTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private readonly TestTenantContext _tenant = new();
    private readonly TestOutbox _outbox = new();
    private readonly TestClock _clock = new();
    private readonly Guid _actor = Guid.NewGuid();

    private CoreDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CoreDbContext(options, _tenant);
    }

    private ProjectService Projects(CoreDbContext db, ReferenceUsageChecker? usage = null) =>
        new(db, _outbox, new TestCorePlatformGateway(), _clock, _tenant, usageChecker: usage);

    private WorkPackageService WorkPackages(CoreDbContext db, ReferenceUsageChecker? usage = null) =>
        new(db, _outbox, _clock, _tenant, usage);

    private static ReferenceUsageChecker Used(long usage, long open) =>
        new([new StubProvider(new ReferenceUsage("procurement", usage, open))]);

    private async Task<Guid> CreateProject(CoreDbContext db)
    {
        var party = TestParties.New(_tenant.Current);
        db.Parties.Add(party);
        await db.SaveChangesAsync();
        var created = await Projects(db).CreateAsync(_actor, new CreateProjectRequest(
            NameAr: "مشروع",
            ProjectType: "residential",
            ContractCurrency: "EGP",
            ClientPartyId: party.Id,
            PlannedStartDate: new DateOnly(2027, 1, 1),
            PlannedEndDate: new DateOnly(2027, 12, 31)));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);
        return created.Value.Id;
    }

    private static CreateWorkPackageRequest WorkPackage(Guid projectId, Guid tradeId) =>
        new(projectId, tradeId, "حزمة", "Package", "quantity", false);

    private async Task<CreateWorkPackageRequest> WorkPackage(CoreDbContext db, Guid projectId) =>
        WorkPackage(projectId, await TestTrades.AddAsync(db, _tenant.Current));

    [DockerFact]
    public async Task Activate_ActivatesPlannedWorkPackages()
    {
        await using var db = CreateDbContext();
        var projectId = await CreateProject(db);
        var package = await WorkPackages(db).CreateAsync(_actor, await WorkPackage(db, projectId));
        Assert.Equal("planned", package.Value.Status);

        var activated = await Projects(db).ActivateAsync(
            projectId, _actor, new ActivateProjectRequest(new DateOnly(2027, 1, 2)));

        Assert.True(activated.IsSuccess, activated.IsFailure ? activated.Error.Message : null);
        var reloaded = await WorkPackages(db).GetAsync(package.Value.Id);
        Assert.Equal("active", reloaded.Value.Status);
        Assert.Contains(_outbox.PublishedEvents.OfType<WorkPackageUpdatedV1>(),
            e => e.WorkPackageId == package.Value.Id && e.Status == "active");
    }

    [DockerFact]
    public async Task Cancel_IsRefusedWhenAnotherModuleUsesTheProject()
    {
        await using var db = CreateDbContext();
        var projectId = await CreateProject(db);

        var refused = await Projects(db, Used(1, 0)).CancelAsync(projectId);
        Assert.Equal(CoreErrorCodes.ProjectInUse, refused.Error.Code);

        var failing = new ReferenceUsageChecker([new StubProvider(null)]);
        var unknown = await Projects(db, failing).CancelAsync(projectId);
        Assert.Equal(CoreErrorCodes.UsageCheckFailed, unknown.Error.Code);

        Assert.True((await Projects(db, Used(0, 0)).CancelAsync(projectId)).IsSuccess);
    }

    [DockerFact]
    public async Task Close_WithOpenItems_NeedsAnOverrideWithAReason()
    {
        await using var db = CreateDbContext();
        var projectId = await CreateProject(db);
        var service = Projects(db);
        await service.ActivateAsync(projectId, _actor, new ActivateProjectRequest(new DateOnly(2027, 1, 2)));
        Assert.True((await service.BeginClosingAsync(projectId)).IsSuccess);
        var end = new DateOnly(2027, 1, 3);
        var blocked = Projects(db, Used(5, 2));

        var plain = await blocked.CloseAsync(projectId, _actor, end, null);
        Assert.Equal(CoreErrorCodes.ProjectCloseBlocked, plain.Error.Code);
        var shortReason = await blocked.CloseAsync(projectId, _actor, end, "short", overrideBlockers: true);
        Assert.Equal(CoreErrorCodes.ProjectCloseBlocked, shortReason.Error.Code);

        var forced = await blocked.CloseAsync(
            projectId, _actor, end, "Owner accepted the open items", overrideBlockers: true);

        Assert.True(forced.IsSuccess, forced.IsFailure ? forced.Error.Message : null);
        Assert.True(Assert.Single(_outbox.PublishedEvents.OfType<ProjectClosedV1>()).Overridden);
    }

    [DockerFact]
    public async Task WorkPackage_CompleteAndArchive_RespectUsage()
    {
        await using var db = CreateDbContext();
        var projectId = await CreateProject(db);
        var id = (await WorkPackages(db).CreateAsync(_actor, await WorkPackage(db, projectId))).Value.Id;

        // Used but not completed: cannot be archived.
        var used = await WorkPackages(db, Used(3, 0)).ArchiveAsync(id);
        Assert.Equal(CoreErrorCodes.WorkPackageInUse, used.Error.Code);

        Assert.True((await WorkPackages(db).ActivateAsync(id)).IsSuccess);
        var open = await WorkPackages(db, Used(3, 1)).CompleteAsync(id);
        Assert.Equal(CoreErrorCodes.WorkPackageOpenItems, open.Error.Code);

        Assert.True((await WorkPackages(db, Used(3, 0)).CompleteAsync(id)).IsSuccess);
        Assert.True((await WorkPackages(db, Used(3, 0)).ArchiveAsync(id)).IsSuccess);
    }

    [DockerFact]
    public async Task BulkCreate_ReportsEachItem_AndKeepsTheGoodOnes()
    {
        await using var db = CreateDbContext();
        var projectId = await CreateProject(db);
        var trade = await TestTrades.AddAsync(db, _tenant.Current);
        var other = await WorkPackage(db, projectId);

        var results = await WorkPackages(db).CreateBulkAsync(
            _actor, [WorkPackage(projectId, trade), WorkPackage(projectId, trade), other]);

        Assert.NotNull(results[0].Item);
        Assert.Equal(CoreErrorCodes.WorkPackageDuplicate, results[1].ErrorCode);
        Assert.NotNull(results[2].Item);
        Assert.Equal(2, await db.WorkPackages.CountAsync(w => w.ProjectId == projectId));
    }

    private sealed class StubProvider(ReferenceUsage? usage) : IReferenceUsageProvider
    {
        public string Module => "procurement";

        public Task<ReferenceUsage> GetUsageAsync(string entityType, Guid entityId, CancellationToken ct = default) =>
            usage is null
                ? throw new InvalidOperationException("Provider is down.")
                : Task.FromResult(usage);
    }
}
