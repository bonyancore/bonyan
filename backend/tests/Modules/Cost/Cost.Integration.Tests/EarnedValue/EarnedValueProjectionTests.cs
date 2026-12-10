using Construction.Cost.Contracts.EarnedValue;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.EarnedValue;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Core.Domain.Ledger;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Planning.Contracts.Events;
using Construction.Platform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.EarnedValue;

/// <summary>
/// CST-204 BR-CST-31…36 on real PostgreSQL: BAC from the current approved budget, AC from the accrued
/// ledger and actual progress from the real Planning verified-progress event through its consumer.
/// No schedule baseline exists on main, so PV/SV/SPI must be null and the missing input named.
/// </summary>
public sealed class EarnedValueProjectionTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    private static readonly DateOnly StatusDate = new(2026, 12, 1);

    [DockerFact]
    public async Task Earned_value_uses_the_approved_budget_the_ledger_and_verified_progress()
    {
        var tenant = TenantId.New();
        var references = await fixture.SeedCoreReferencesAsync(tenant);
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();

        await SeedApprovedBudgetAsync(db, tenant, references.ProjectId,
            [(references.WorkPackageId, references.CostCodeId, 1_200_000m)]);
        await SeedAccruedCostAsync(db, tenant, references.ProjectId,
            references.WorkPackageId, references.CostCodeId, 540_000m);
        await ProjectVerifiedProgressAsync(scope, tenant, references.ProjectId, references.WorkPackageId, 40m);

        var service = scope.ServiceProvider.GetRequiredService<IEarnedValueService>();
        var result = await service.GetAsync(new EarnedValueQuery(references.ProjectId, StatusDate), includeAmounts: true);

        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error.Message);

        var value = result.Value;
        Assert.Equal(1_200_000m, value.Bac);
        Assert.Equal(480_000m, value.Ev);
        Assert.Equal(540_000m, value.AccruedCost);
        Assert.Equal(-60_000m, value.Cv);
        Assert.Equal(0.88888889m, value.Cpi);
        Assert.Equal(40m, value.ActualPercent);
        Assert.Null(value.Pv);
        Assert.Null(value.Sv);
        Assert.Null(value.Spi);
        Assert.Equal([EarnedValueInputs.ScheduleBaseline], value.MissingInputs);
        Assert.Equal("ev-1.0", value.FormulaVersion);
    }

    [DockerFact]
    public async Task A_snapshot_keeps_its_inputs_and_is_stored_once()
    {
        var tenant = TenantId.New();
        var references = await fixture.SeedCoreReferencesAsync(tenant);
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        await SeedApprovedBudgetAsync(db, tenant, references.ProjectId,
            [(references.WorkPackageId, references.CostCodeId, 1_200_000m)]);
        await SeedAccruedCostAsync(db, tenant, references.ProjectId,
            references.WorkPackageId, references.CostCodeId, 540_000m);
        await ProjectVerifiedProgressAsync(scope, tenant, references.ProjectId, references.WorkPackageId, 40m);

        var service = scope.ServiceProvider.GetRequiredService<IEarnedValueService>();
        var query = new EarnedValueQuery(references.ProjectId, StatusDate);

        var first = await service.CreateSnapshotAsync(query, Guid.CreateVersion7());
        var second = await service.CreateSnapshotAsync(query, Guid.CreateVersion7());

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.Id, second.Value.Id);
        Assert.Equal("ev-1.0", first.Value.FormulaVersion);
        Assert.Equal(1_200_000m, first.Value.Bac);
        Assert.Equal(540_000m, first.Value.AccruedCost);
        Assert.Equal(480_000m, first.Value.Ev);
        Assert.Null(first.Value.BaselineId);
        Assert.Null(first.Value.Pv);
        Assert.NotNull(first.Value.ProgressRecordId);

        var stored = await db.EarnedValueSnapshots.AsNoTracking()
            .CountAsync(snapshot => snapshot.ProjectId == references.ProjectId);
        Assert.Equal(1, stored);

        var otherTenant = TenantId.New();
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.AddWithValue("tenantId", otherTenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var queryRows = connection.CreateCommand();
        queryRows.Transaction = transaction;
        queryRows.CommandText = "SELECT count(*) FROM cost.earned_value_snapshots;";
        Assert.Equal(0L, (long)(await queryRows.ExecuteScalarAsync() ?? -1L));
        await transaction.RollbackAsync();
    }

    [DockerFact]
    public async Task A_project_without_an_approved_budget_is_rejected_with_a_named_code()
    {
        var tenant = TenantId.New();
        var references = await fixture.SeedCoreReferencesAsync(tenant);
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);

        var service = scope.ServiceProvider.GetRequiredService<IEarnedValueService>();
        var result = await service.GetAsync(new EarnedValueQuery(references.ProjectId, StatusDate), includeAmounts: true);

        Assert.False(result.IsSuccess);
        Assert.Equal("cost.earned_value_bac_unavailable", result.Error.Code);
    }

    [DockerFact]
    public async Task Multiple_work_packages_sum_their_money_then_derive_the_ratio()
    {
        var tenant = TenantId.New();
        var bulk = await fixture.SeedBulkReferencesAsync(tenant, workPackageCount: 2, costCodeCount: 1);
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        var costCodeId = bulk.CostCodeIds[0];

        await SeedApprovedBudgetAsync(db, tenant, bulk.ProjectId,
        [
            (bulk.WorkPackageIds[0], costCodeId, 800_000m),
            (bulk.WorkPackageIds[1], costCodeId, 400_000m)
        ]);
        await SeedAccruedCostAsync(db, tenant, bulk.ProjectId,
            bulk.WorkPackageIds[0], costCodeId, 300_000m);

        await ProjectVerifiedProgressAsync(scope, tenant, bulk.ProjectId, bulk.WorkPackageIds[0], 50m);
        await ProjectVerifiedProgressAsync(scope, tenant, bulk.ProjectId, bulk.WorkPackageIds[1], 25m);

        var service = scope.ServiceProvider.GetRequiredService<IEarnedValueService>();
        var result = await service.GetAsync(
            new EarnedValueQuery(bulk.ProjectId, StatusDate), includeAmounts: true);

        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error.Message);

        var value = result.Value;

        // EV = 800,000 x 50% + 400,000 x 25% = 500,000. Averaging the two child ratios would give
        // 37.5% and a different EV, which BR-CST-35 forbids.
        Assert.Equal(1_200_000m, value.Bac);
        Assert.Equal(500_000m, value.Ev);
        Assert.Equal(300_000m, value.AccruedCost);
        Assert.Equal(200_000m, value.Cv);
        Assert.Equal(41.66666667m, value.ActualPercent);
        Assert.Equal(1.66666667m, value.Cpi);
        Assert.NotEqual(37.5m, value.ActualPercent);
        Assert.Null(value.Pv);
        Assert.Null(value.Sv);
        Assert.Null(value.Spi);
    }

    [DockerFact]
    public async Task An_unknown_snapshot_is_not_found()
    {
        var tenant = TenantId.New();
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);

        var service = scope.ServiceProvider.GetRequiredService<IEarnedValueService>();
        var result = await service.GetSnapshotAsync(Guid.CreateVersion7(), includeAmounts: true);

        Assert.False(result.IsSuccess);
        Assert.Equal("cost.earned_value_snapshot_not_found", result.Error.Code);
    }

    private ServiceProvider BuildProvider()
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

        return services.BuildServiceProvider();
    }

    private static async Task SeedApprovedBudgetAsync(
        CostDbContext db,
        TenantId tenant,
        Guid projectId,
        IReadOnlyList<(Guid WorkPackageId, Guid CostCodeId, decimal Amount)> lines)
    {
        var budgetId = Guid.CreateVersion7();
        var budget = CostBudget.CreateDraft(budgetId, tenant, projectId, "SAR");
        var budgetLines = lines
            .Select(item => CostBudgetLine.Create(
                Guid.CreateVersion7(),
                tenant,
                budgetId,
                item.WorkPackageId,
                item.CostCodeId,
                material: item.Amount,
                labour: 0m,
                subcontract: 0m,
                equipment: 0m,
                other: 0m,
                referenceStatus: BudgetReferenceStatus.Verified))
            .ToList();

        budget.ReplaceLines(budgetLines);

        // The database freezes the lines of a non-draft budget, so the draft is stored first and the
        // approval is an update of the same row, exactly as the service does it.
        db.Budgets.Add(budget);
        await db.SaveChangesAsync();

        budget.Submit();
        budget.MarkApproved(null, DateTimeOffset.UtcNow);
        budget.ClearDomainEvents();
        await db.SaveChangesAsync();
    }

    private static async Task SeedAccruedCostAsync(
        CostDbContext db,
        TenantId tenant,
        Guid projectId,
        Guid? workPackageId,
        Guid? costCodeId,
        decimal amount)
    {
        var sourceId = Guid.CreateVersion7();
        var draft = new LedgerEntryDraft(
            projectId,
            workPackageId,
            costCodeId,
            "material",
            CostMeasure.Accrued,
            EntryKind.Accrual,
            Amount: amount,
            Currency: "SAR",
            FxRate: 1m,
            VatAmountBase: 0m,
            PostingDate: new DateOnly(2026, 11, 15),
            SourceType: "cst204-test",
            SourceId: sourceId,
            SourceLineId: null,
            SourceVersion: 1,
            PostingKey: $"cst204:test:{sourceId:N}:accrual");

        var entry = CostEntry.Create(
            Guid.CreateVersion7(),
            tenant,
            draft,
            periodId: Guid.CreateVersion7(),
            fxRate: 1m,
            createdAt: DateTimeOffset.UtcNow,
            isLatePosting: false,
            originalPostingDate: null);

        db.Entries.Add(entry);
        await db.SaveChangesAsync();
    }

    private static async Task ProjectVerifiedProgressAsync(
        AsyncServiceScope scope,
        TenantId tenant,
        Guid projectId,
        Guid workPackageId,
        decimal percentage)
    {
        var payload = new ProgressVerifiedV1(
            ProgressRecordId: Guid.CreateVersion7(),
            Version: 1,
            WorkPackageId: workPackageId,
            ActivityId: Guid.CreateVersion7(),
            ZoneId: null,
            EntryDate: new DateOnly(2026, 11, 30),
            VerifiedQty: null,
            VerifiedCumulativeQty: null,
            UnitCode: null,
            ActivityPctVerified: percentage,
            WpPctVerified: percentage,
            ProjectPctVerified: percentage,
            WeightBasis: "budget",
            AsOfDate: new DateOnly(2026, 11, 30),
            VerifiedBy: Guid.CreateVersion7(),
            SelfVerified: false,
            AutoVerified: false,
            SupersedesProgressRecordId: null);

        var envelope = EventEnvelope<ProgressVerifiedV1>.Create(
            payload,
            tenant.Value,
            projectId: projectId,
            occurredAt: new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));

        var consumer = scope.ServiceProvider.GetRequiredService<IEventHandler<ProgressVerifiedV1>>();
        await consumer.HandleAsync(envelope);
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }
}
