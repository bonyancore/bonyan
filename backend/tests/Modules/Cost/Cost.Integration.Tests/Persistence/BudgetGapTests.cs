using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cost.Integration.Tests.Persistence;

/// <summary>
/// The two CST-201 gaps closed on this branch:
/// <list type="bullet">
/// <item>field-level visibility: a caller without <c>cost.budget.view_amounts</c> never receives a
/// amount, and the value is null rather than zero;</item>
/// <item>reference validation: a line may only point at an active work package of the budget's own
/// project and at an active, postable cost code.</item>
/// </list>
/// </summary>
public sealed class BudgetGapTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    // ---------- Field-level visibility ----------

    [DockerFact]
    public async Task Amounts_AreOmitted_WhenTheCallerCannotViewAmounts()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateWithOneLineAsync(scope);

        var hidden = await scope.Service.GetAsync(budget.Id, includeAmounts: false);

        Assert.True(hidden.IsSuccess, Describe(hidden));
        Assert.Null(hidden.Value.TotalAmount);

        var line = Assert.Single(hidden.Value.Lines);
        Assert.Null(line.Material);
        Assert.Null(line.Labour);
        Assert.Null(line.Subcontract);
        Assert.Null(line.Equipment);
        Assert.Null(line.Other);
        Assert.Null(line.TotalAmount);
        Assert.Null(line.BudgetQty);
        Assert.Null(line.BudgetUnitRate);
    }

    [DockerFact]
    public async Task Structure_IsStillVisible_WhenAmountsAreHidden()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateWithOneLineAsync(scope);

        var hidden = await scope.Service.GetAsync(budget.Id, includeAmounts: false);

        Assert.True(hidden.IsSuccess, Describe(hidden));
        Assert.Equal(budget.Id, hidden.Value.Id);
        Assert.Equal(budget.ProjectId, hidden.Value.ProjectId);
        Assert.Equal(budget.Status, hidden.Value.Status);
        Assert.Equal(budget.Version, hidden.Value.Version);
        Assert.Equal(budget.Currency, hidden.Value.Currency);

        var line = Assert.Single(hidden.Value.Lines);
        Assert.Equal(scope.WorkPackageId, line.WorkPackageId);
        Assert.Equal(scope.CostCodeId, line.CostCodeId);
        Assert.Equal("verified", line.ReferenceStatus);
    }

    [DockerFact]
    public async Task Amounts_AreReturned_WhenTheCallerMayViewAmounts()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateWithOneLineAsync(scope);

        var visible = await scope.Service.GetAsync(budget.Id, includeAmounts: true);

        Assert.True(visible.IsSuccess, Describe(visible));
        Assert.Equal(250m, visible.Value.TotalAmount);

        var line = Assert.Single(visible.Value.Lines);
        Assert.Equal(250m, line.Material);
        Assert.Equal(250m, line.TotalAmount);
    }

    [DockerFact]
    public async Task HiddenAmounts_AreNull_NotZero_SoTheyCannotBeMistakenForRealValues()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateWithOneLineAsync(scope);

        var hidden = await scope.Service.GetAsync(budget.Id, includeAmounts: false);

        Assert.True(hidden.IsSuccess, Describe(hidden));

        // A zero would read as "this budget costs nothing"; null reads as "not shown to you".
        Assert.NotEqual(0m, hidden.Value.TotalAmount);
        Assert.Null(hidden.Value.TotalAmount);
    }

    // ---------- Reference validation ----------

    [DockerFact]
    public async Task Line_IsVerified_WhenTheWorkPackageBelongsToTheBudgetProject()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateWithOneLineAsync(scope);

        var line = Assert.Single(budget.Lines);
        Assert.Equal("verified", line.ReferenceStatus);
    }

    [DockerFact]
    public async Task Line_StaysUnverified_WhenTheWorkPackageBelongsToAnotherProject()
    {
        await using var scope = await OpenAsync();

        // A real, active work package in a different project of the same tenant.
        var foreignWorkPackageId = await scope.SeedForeignWorkPackageAsync();

        var created = await scope.Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(scope.ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        var lines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(foreignWorkPackageId, scope.CostCodeId, 100m, 0m, 0m, 0m, 0m)]));
        Assert.True(lines.IsSuccess, Describe(lines));

        var line = Assert.Single(lines.Value.Lines);
        Assert.Equal("unverified", line.ReferenceStatus);
    }

    [DockerFact]
    public async Task Submit_IsRefused_WhenAWorkPackageBelongsToAnotherProject()
    {
        await using var scope = await OpenAsync();
        var foreignWorkPackageId = await scope.SeedForeignWorkPackageAsync();

        var created = await scope.Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(scope.ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        Assert.True((await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(foreignWorkPackageId, scope.CostCodeId, 100m, 0m, 0m, 0m, 0m)]))).IsSuccess);

        var submitted = await scope.Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);

        Assert.False(submitted.IsSuccess);
        Assert.Equal(CostErrorCodes.ReferenceCatalogUnavailable, submitted.Error.Code);
    }

    [DockerFact]
    public async Task Line_StaysUnverified_WhenTheWorkPackageIsNotActive()
    {
        await using var scope = await OpenAsync();
        var inactiveWorkPackageId = await scope.SeedInactiveWorkPackageAsync();

        var created = await scope.Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(scope.ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        var lines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(inactiveWorkPackageId, scope.CostCodeId, 100m, 0m, 0m, 0m, 0m)]));
        Assert.True(lines.IsSuccess, Describe(lines));

        Assert.Equal("unverified", Assert.Single(lines.Value.Lines).ReferenceStatus);
    }

    [DockerFact]
    public async Task Line_StaysUnverified_WhenTheCostCodeIsNotPostable()
    {
        await using var scope = await OpenAsync();
        var nonPostableCostCodeId = await scope.SeedNonPostableCostCodeAsync();

        var created = await scope.Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(scope.ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        var lines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(scope.WorkPackageId, nonPostableCostCodeId, 100m, 0m, 0m, 0m, 0m)]));
        Assert.True(lines.IsSuccess, Describe(lines));

        Assert.Equal("unverified", Assert.Single(lines.Value.Lines).ReferenceStatus);
    }

    // ---------- helpers ----------

    private static async Task<BudgetDto> CreateWithOneLineAsync(BudgetScope scope)
    {
        var created = await scope.Service.CreateAsync(
            Guid.CreateVersion7(), new CreateBudgetRequest(scope.ProjectId));
        Assert.True(created.IsSuccess, Describe(created));

        var lines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            null,
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(scope.WorkPackageId, scope.CostCodeId, 250m, 0m, 0m, 0m, 0m)]));
        Assert.True(lines.IsSuccess, Describe(lines));

        return lines.Value;
    }

    private static string Describe<T>(Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    private async Task<BudgetScope> OpenAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext, AnonymousUserContext>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddCoreInfrastructure(configuration);
        services.AddPlatformInfrastructure(configuration);
        services.AddCostInfrastructure(configuration);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var tenant = TenantId.New();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        var references = await fixture.SeedCoreReferencesAsync(tenant);

        return new BudgetScope(
            provider,
            scope,
            scope.ServiceProvider.GetRequiredService<IBudgetService>(),
            fixture,
            tenant,
            references.ProjectId,
            references.WorkPackageId,
            references.CostCodeId);
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }

    private sealed class BudgetScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        IBudgetService service,
        CostPostgresFixture fixture,
        TenantId tenant,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId) : IAsyncDisposable
    {
        public IBudgetService Service { get; } = service;

        public Guid ProjectId { get; } = projectId;

        public Guid WorkPackageId { get; } = workPackageId;

        public Guid CostCodeId { get; } = costCodeId;

        /// <summary>An active work package that belongs to a different project of the same tenant.</summary>
        public Task<Guid> SeedForeignWorkPackageAsync() =>
            SeedWorkPackageAsync(targetProjectId: Guid.CreateVersion7(), activate: true);

        /// <summary>An inactive work package inside the budget's own project.</summary>
        public Task<Guid> SeedInactiveWorkPackageAsync() =>
            SeedWorkPackageAsync(targetProjectId: ProjectId, activate: false);

        /// <summary>A cost code that exists and is active but is not postable (a parent node).</summary>
        public async Task<Guid> SeedNonPostableCostCodeAsync()
        {
            var options = new DbContextOptionsBuilder<CoreDbContext>()
                .UseNpgsql(fixture.AdminConnectionString)
                .UseSnakeCaseNamingConvention()
                .Options;

            var tenantContext = new SettableTenantContext();
            tenantContext.SetTenant(tenant);

            await using var db = new CoreDbContext(options, tenantContext);

            var costCodeId = Guid.CreateVersion7();
            db.CostCodes.Add(CostCode.Create(
                costCodeId,
                tenant,
                "CC-" + costCodeId.ToString("N")[^6..],
                "ظƒظˆط¯ ط£ط¨",
                "Parent cost code",
                level: 1,
                path: "CC-" + costCodeId.ToString("N")[^6..],
                sortOrder: 99,
                isPostable: false,
                category: CostCodeCategories.Material));

            await db.SaveChangesAsync();
            return costCodeId;
        }

        private async Task<Guid> SeedWorkPackageAsync(Guid targetProjectId, bool activate)
        {
            var options = new DbContextOptionsBuilder<CoreDbContext>()
                .UseNpgsql(fixture.AdminConnectionString)
                .UseSnakeCaseNamingConvention()
                .Options;

            var tenantContext = new SettableTenantContext();
            tenantContext.SetTenant(tenant);

            await using var db = new CoreDbContext(options, tenantContext);

            // The project row must exist for the work package to be a real reference.
            if (!await db.Projects.AnyAsync(project => project.Id == targetProjectId))
            {
                // COR-107 made the project's client a real party; the project cannot be inserted
                // with a client id that no party row carries.
                var clientPartyId = Guid.CreateVersion7();
                db.Parties.Add(Party.Create(
                    clientPartyId,
                    tenant,
                    "PTY-" + clientPartyId.ToString("N")[^8..],
                    PartyKind.Company,
                    "another project client",
                    "EG",
                    requiresReview: false,
                    nameAr: "طرف آخر",
                    nameEn: "Another client"));

                db.Projects.Add(Project.Create(
                    targetProjectId,
                    tenant,
                    "PRJ-" + targetProjectId.ToString("N")[^8..],
                    "مشروع آخر",
                    ProjectType.Commercial,
                    "SAR",
                    nameEn: "Another project",
                    clientPartyId: clientPartyId,
                    plannedStartDate: new DateOnly(2026, 1, 1),
                    plannedEndDate: new DateOnly(2026, 12, 31)));
            }

            var workPackageId = Guid.CreateVersion7();
            var workPackage = WorkPackage.Create(
                workPackageId,
                tenant,
                targetProjectId,
                ProjectStatus.Setup,
                Guid.CreateVersion7(),
                "WP-" + workPackageId.ToString("N")[^6..],
                "حزمة أعمال",
                "Work package",
                ProgressMethod.Quantity,
                isTimeRelated: false);

            if (activate)
            {
                workPackage.Activate();
            }

            db.WorkPackages.Add(workPackage);
            await db.SaveChangesAsync();

            return workPackageId;
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
