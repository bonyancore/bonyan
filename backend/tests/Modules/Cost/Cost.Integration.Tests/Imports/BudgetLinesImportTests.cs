using Construction.Platform.Contracts;
using System.Data.Common;
using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Imports;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cost.Integration.Tests.Imports;

/// <summary>
/// PLT-210 real wiring, W01–W04: <c>cost.budget_lines</c> is the first real import type, and it
/// commits through the Cost aggregate inside the caller's transaction on real PostgreSQL.
/// </summary>
public sealed class BudgetLinesImportTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    [DockerFact]
    public async Task W01_Import_AddsLinesToTheDraft_AndRecomputesTheTotal()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateDraftAsync(scope);
        var handler = Handler(scope);

        var rows = new List<ImportRowInput>
        {
            Row(2, scope.WorkPackageId, scope.CostCodeId, material: 100m, labour: 50m),
            Row(3, scope.WorkPackageId, scope.SecondCostCodeId, labour: 25.5m)
        };

        var validation = await handler.ValidateAsync(rows, scope.Context(budget.Id));
        Assert.False(validation.HasErrors);

        var ids = await scope.CommitAsync(handler, budget.Id, rows);
        Assert.Equal(2, ids.Count);

        var stored = await scope.Db.Budgets
            .AsNoTracking()
            .Where(candidate => candidate.Id == budget.Id)
            .Select(candidate => new { candidate.TotalAmount, Lines = candidate.Lines.Count })
            .FirstAsync();

        Assert.Equal(2, stored.Lines);
        Assert.Equal(175.5m, stored.TotalAmount);
    }

    [DockerFact]
    public async Task W02_ACommitAgainstANonDraftBudget_IsRefused()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateDraftAsync(scope);

        var cancelled = await scope.Budgets.CancelAsync(budget.Id, null);
        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Code : "ok");

        var handler = Handler(scope);
        var rows = new List<ImportRowInput> { Row(2, scope.WorkPackageId, scope.CostCodeId, material: 10m) };

        var validation = await handler.ValidateAsync(rows, scope.Context(budget.Id));

        Assert.True(validation.HasErrors);
        Assert.Contains(validation.Issues, issue => issue.Code == "cost.budget_not_editable");

        await Assert.ThrowsAsync<BudgetImportException>(
            () => scope.CommitAsync(handler, budget.Id, rows));
    }

    [Fact]
    public void W03_TheImportPermissionIsDeclaredAndCatalogued()
    {
        Assert.Equal("cost.budget.import", CostPermissions.BudgetImport);
        Assert.Contains(
            CostPermissions.BudgetImport,
            new Construction.Cost.CostModule().Permissions.Select(definition => definition.Code));
        Assert.Contains(CostPermissions.BudgetImport, ModulePermissionCatalog.All);
    }

    [DockerFact]
    public async Task W04_ImportedLinesStayUnverified()
    {
        await using var scope = await OpenAsync();
        var budget = await CreateDraftAsync(scope);
        var handler = Handler(scope);

        await scope.CommitAsync(
            handler,
            budget.Id,
            [Row(2, scope.WorkPackageId, scope.CostCodeId, material: 5m)]);

        var statuses = await scope.Db.Budgets
            .AsNoTracking()
            .Where(candidate => candidate.Id == budget.Id)
            .SelectMany(candidate => candidate.Lines)
            .Select(line => line.ReferenceStatus)
            .ToListAsync();

        Assert.Single(statuses);
        Assert.Equal(BudgetReferenceStatus.Unverified, statuses[0]);
    }

    private static IImportTypeHandler Handler(ImportScope scope) =>
        scope.ServiceProvider.GetServices<IImportTypeHandler>()
            .Single(handler => handler.Code == "cost.budget_lines");

    private static async Task<BudgetDto> CreateDraftAsync(ImportScope scope)
    {
        var created = await scope.Budgets.CreateAsync(
            Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));

        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : "ok");
        return created.Value;
    }

    private static ImportRowInput Row(
        int rowNo,
        Guid workPackageId,
        Guid costCodeId,
        decimal material = 0m,
        decimal labour = 0m) =>
        new(
            rowNo,
            new Dictionary<string, string?>
            {
                ["workPackageId"] = workPackageId.ToString(),
                ["costCodeId"] = costCodeId.ToString()
            },
            new Dictionary<string, object?>
            {
                ["workPackageId"] = workPackageId,
                ["costCodeId"] = costCodeId,
                ["material"] = material,
                ["labour"] = labour
            });

    private async Task<ImportScope> OpenAsync()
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

        return new ImportScope(provider, scope, tenant, references);
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }

    private sealed class ImportScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        TenantId tenant,
        (Guid ProjectId, Guid WorkPackageId, Guid CostCodeId, Guid SecondCostCodeId) references)
        : IAsyncDisposable
    {
        public Guid ProjectId { get; } = references.ProjectId;

        public Guid WorkPackageId { get; } = references.WorkPackageId;

        public Guid CostCodeId { get; } = references.CostCodeId;

        public Guid SecondCostCodeId { get; } = references.SecondCostCodeId;

        public IServiceProvider ServiceProvider => scope.ServiceProvider;

        public CostDbContext Db { get; } = scope.ServiceProvider.GetRequiredService<CostDbContext>();

        public IBudgetService Budgets { get; } =
            scope.ServiceProvider.GetRequiredService<IBudgetService>();

        public ImportContext Context(Guid budgetId) =>
            new(
                tenant,
                Guid.CreateVersion7(),
                ProjectId,
                ImportMode.AllOrNothing,
                new Dictionary<string, string> { ["budgetId"] = budgetId.ToString() });

        public async Task<IReadOnlyList<Guid>> CommitAsync(
            IImportTypeHandler handler,
            Guid budgetId,
            IReadOnlyList<ImportRowInput> rows)
        {
            var connection = Db.Database.GetDbConnection();
            await Db.Database.OpenConnectionAsync();

            await using var transaction = await Db.Database.BeginTransactionAsync();
            try
            {
                var ids = await handler.CommitChunkAsync(
                    rows, Context(budgetId), connection, transaction.GetDbTransaction());

                await transaction.CommitAsync();
                return ids;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
            finally
            {
                await Db.Database.CloseConnectionAsync();
            }
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
