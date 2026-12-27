using System.Globalization;
using Construction.Contracts.Contracts.Events;
using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Outbox;

public sealed class ContractsCostConsumersPostgresTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    private const string ContractSignedEventType = "contracts.contract.signed.v1";
    private static readonly DateTimeOffset At = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    [DockerFact]
    public async Task ContractSigned_DeliveriesAreIdempotent_AndRlsIsolatesTenants()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        await SeedTenantRowAsync(tenantA.Value, "SAR");
        await SeedTenantRowAsync(tenantB.Value, "SAR");
        var refsA = await fixture.SeedCoreReferencesAsync(tenantA);
        await fixture.SeedCoreReferencesAsync(tenantB);

        await using var provider = BuildProvider();

        var contractId = Guid.CreateVersion7();
        var signed = new ContractSignedV1(
            contractId, Guid.CreateVersion7(), refsA.ProjectId, Guid.CreateVersion7(),
            "CON-208B-1", "lump_sum", "SAR", 1_000_000.00005m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            5m, 10m, 20m, 15m, 30, 1_000_000m, new DateOnly(2025, 12, 20));
        var eventId = Guid.CreateVersion7();

        await DispatchAsync(provider, tenantA.Value, refsA.ProjectId, ContractSignedEventType, signed, eventId);
        // Same event id: suppressed by platform.processed_events.
        await DispatchAsync(provider, tenantA.Value, refsA.ProjectId, ContractSignedEventType, signed, eventId);
        // New event id for the same contract: suppressed by the contract existence check.
        await DispatchAsync(provider, tenantA.Value, refsA.ProjectId, ContractSignedEventType, signed, Guid.CreateVersion7());

        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.contract_values WHERE contract_id = @value;",
            contractId));

        // Under the app role, forced RLS shows the row only to its own tenant.
        Assert.Equal(1, await CountAsAppAsync(
            tenantA.Value,
            "SELECT count(*) FROM cost.contract_values WHERE contract_id = @value;",
            contractId));
        Assert.Equal(0, await CountAsAppAsync(
            tenantB.Value,
            "SELECT count(*) FROM cost.contract_values WHERE contract_id = @value;",
            contractId));
    }

    [DockerFact]
    public async Task VariationApproved_WaitsForApprovedBudget_ThenCreatesOnePendingProposal()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);

        await using var provider = BuildProvider();

        var variationOrderId = Guid.CreateVersion7();
        var variation = new VariationOrderApprovedV1(
            variationOrderId, "VO-208B-1", Guid.CreateVersion7(), refs.ProjectId,
            "omission", -25_000.12345m, "SAR", 3, null, Guid.CreateVersion7(), At);
        var eventId = Guid.CreateVersion7();

        // No approved budget yet: fail with the existing Cost budget-not-found code so the outbox retries.
        var error = await Assert.ThrowsAsync<DomainRuleViolation>(() =>
            DispatchAsync(provider, tenant.Value, refs.ProjectId, VariationOrderApprovedV1.EventTypeName, variation, eventId));
        Assert.Equal(CostErrorCodes.BudgetNotFound, error.Code);
        Assert.Equal(0, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.budget_revision_proposals WHERE variation_order_id = @value;",
            variationOrderId));

        var budgetId = await SeedApprovedBudgetAsync(
            provider, tenant, refs.ProjectId, refs.WorkPackageId, refs.CostCodeId);

        // The failed transaction rolled back its processed_events row, so the same event id is accepted now.
        await DispatchAsync(provider, tenant.Value, refs.ProjectId, VariationOrderApprovedV1.EventTypeName, variation, eventId);
        await DispatchAsync(provider, tenant.Value, refs.ProjectId, VariationOrderApprovedV1.EventTypeName, variation, eventId);
        await DispatchAsync(provider, tenant.Value, refs.ProjectId, VariationOrderApprovedV1.EventTypeName, variation, Guid.CreateVersion7());

        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.budget_revision_proposals WHERE variation_order_id = @value;",
            variationOrderId));
        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.budget_revision_proposals WHERE budget_id = @value AND status = 'pending' AND approved_amount = -25000.1235;",
            budgetId));
        // A variation is never an automatic ledger posting and never changes the budget total.
        Assert.Equal(0, await CountAsAdminAsync(
            $"SELECT count(*) FROM cost.cost_entries WHERE tenant_id = '{tenant.Value}'::uuid;"));
        Assert.Equal(1, await CountAsAdminAsync(
            $"SELECT count(*) FROM cost.budgets WHERE id = '{budgetId}'::uuid AND status = 'approved';"));
    }

    [DockerFact]
    public async Task PaymentCertified_IsIdempotent_AndAllocatesRevenueAcrossWorkPackages()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);

        await using var provider = BuildProvider();

        var applicationId = Guid.CreateVersion7();
        var wpB = Guid.CreateVersion7();
        var certified = new PaymentApplicationCertifiedV1(
            applicationId, Guid.CreateVersion7(), Guid.CreateVersion7(), refs.ProjectId,
            CertifiedGross: 100m,
            CertifiedRetention: 5m,
            CertifiedAdvanceRecovery: 10m,
            CertifiedNet: 75m,
            CertifiedVat: 11.25m,
            CertifiedPayable: 86.25m,
            CertifiedDate: new DateOnly(2026, 12, 20),
            DueDate: new DateOnly(2027, 1, 19),
            Currency: "SAR",
            ByWorkPackage:
            [
                new WorkPackageAmountV1(refs.WorkPackageId, 33.3333m),
                new WorkPackageAmountV1(wpB, 33.3333m),
                new WorkPackageAmountV1(Guid.CreateVersion7(), 33.3333m)
            ]);
        var eventId = Guid.CreateVersion7();

        await DispatchAsync(provider, tenant.Value, refs.ProjectId, PaymentApplicationCertifiedV1.EventTypeName, certified, eventId);
        await DispatchAsync(provider, tenant.Value, refs.ProjectId, PaymentApplicationCertifiedV1.EventTypeName, certified, eventId);
        await DispatchAsync(provider, tenant.Value, refs.ProjectId, PaymentApplicationCertifiedV1.EventTypeName, certified, Guid.CreateVersion7());

        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.revenue_certifications WHERE application_id = @value;",
            applicationId));
        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.revenue_certifications WHERE application_id = @value AND certified_gross = 100 AND certified_payable = 86.25 AND certified_retention = 5 AND certified_advance_recovery = 10 AND is_suspended = false AND period_id IS NOT NULL;",
            applicationId));
        Assert.Equal(3, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.revenue_certification_lines l JOIN cost.revenue_certifications c ON c.id = l.certification_id WHERE c.application_id = @value;",
            applicationId));
        Assert.Equal(100m, await SumAsAdminAsync(
            "SELECT COALESCE(sum(l.gross_amount), 0) FROM cost.revenue_certification_lines l JOIN cost.revenue_certifications c ON c.id = l.certification_id WHERE c.application_id = @value;",
            applicationId));
    }

    [DockerFact]
    public async Task PaymentCertified_ClosedPeriod_RollsForwardOrParksInSuspenseByPolicy()
    {
        var rollForwardTenant = TenantId.New();
        var suspendTenant = TenantId.New();
        await SeedTenantRowAsync(rollForwardTenant.Value, "SAR");
        await SeedTenantRowAsync(suspendTenant.Value, "SAR");
        var rollForwardRefs = await fixture.SeedCoreReferencesAsync(rollForwardTenant);
        var suspendRefs = await fixture.SeedCoreReferencesAsync(suspendTenant);

        await SeedClosedPeriodAsync(rollForwardTenant, rollForwardRefs.ProjectId, 2026, 12);
        await SeedClosedPeriodAsync(suspendTenant, suspendRefs.ProjectId, 2026, 12);
        await SeedLatePostingPolicyAsync(suspendTenant.Value, "suspend");

        await using var provider = BuildProvider();

        var rolledApplicationId = Guid.CreateVersion7();
        var rolled = BuildCertified(rolledApplicationId, rollForwardRefs.ProjectId);
        await DispatchAsync(provider, rollForwardTenant.Value, rollForwardRefs.ProjectId,
            PaymentApplicationCertifiedV1.EventTypeName, rolled, Guid.CreateVersion7());

        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.revenue_certifications WHERE application_id = @value AND is_late_posting = true AND is_suspended = false AND original_posting_date = DATE '2026-12-20' AND period_id IN (SELECT id FROM cost.cost_periods WHERE year = 2027 AND month = 1);",
            rolledApplicationId));

        var parkedApplicationId = Guid.CreateVersion7();
        var parked = BuildCertified(parkedApplicationId, suspendRefs.ProjectId);
        await DispatchAsync(provider, suspendTenant.Value, suspendRefs.ProjectId,
            PaymentApplicationCertifiedV1.EventTypeName, parked, Guid.CreateVersion7());

        Assert.Equal(1, await CountAsAdminAsync(
            "SELECT count(*) FROM cost.revenue_certifications WHERE application_id = @value AND is_late_posting = true AND is_suspended = true AND period_id IN (SELECT id FROM cost.cost_periods WHERE year = 2026 AND month = 12 AND status = 'closed');",
            parkedApplicationId));
    }

    private static PaymentApplicationCertifiedV1 BuildCertified(Guid applicationId, Guid projectId) =>
        new(
            applicationId, Guid.CreateVersion7(), Guid.CreateVersion7(), projectId,
            CertifiedGross: 50m,
            CertifiedRetention: 2.5m,
            CertifiedAdvanceRecovery: 5m,
            CertifiedNet: 42.5m,
            CertifiedVat: 6.375m,
            CertifiedPayable: 48.875m,
            CertifiedDate: new DateOnly(2026, 12, 20),
            DueDate: new DateOnly(2027, 1, 19),
            Currency: "SAR",
            ByWorkPackage: [new WorkPackageAmountV1(Guid.CreateVersion7(), 50m)]);

    private ServiceProvider BuildProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext, AnonymousUserContext>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddCoreInfrastructure(config);
        services.AddPlatformInfrastructure(config);
        services.AddCostInfrastructure(config);
        return services.BuildServiceProvider();
    }

    private static async Task DispatchAsync<TEvent>(
        ServiceProvider provider,
        Guid tenantId,
        Guid projectId,
        string eventType,
        TEvent payload,
        Guid eventId)
    {
        var envelope = new EventEnvelope<TEvent>(
            eventId,
            eventType,
            At,
            tenantId,
            projectId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            null,
            payload);

        var handlers = provider.GetServices<IEventHandler<TEvent>>().ToList();
        Assert.NotEmpty(handlers);

        foreach (var handler in handlers)
        {
            await handler.HandleAsync(envelope, CancellationToken.None);
        }
    }

    private static async Task<Guid> SeedApprovedBudgetAsync(
        ServiceProvider provider,
        TenantId tenant,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId)
    {
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();

        var budgetId = Guid.CreateVersion7();
        var budget = CostBudget.CreateDraft(budgetId, tenant, projectId, "SAR");
        budget.ReplaceLines(
        [
            CostBudgetLine.Create(
                Guid.CreateVersion7(),
                tenant,
                budgetId,
                workPackageId,
                costCodeId,
                material: 100m,
                labour: 0m,
                subcontract: 0m,
                equipment: 0m,
                other: 0m,
                referenceStatus: BudgetReferenceStatus.Verified)
        ]);

        db.Budgets.Add(budget);
        await db.SaveChangesAsync();
        budget.Submit();
        budget.MarkApproved(null, At);
        budget.ClearDomainEvents();
        await db.SaveChangesAsync();
        return budgetId;
    }

    private async Task<long> CountAsAdminAsync(string sql, Guid? value = null) =>
        await ScalarAsync(fixture.AdminConnectionString, null, sql, value);

    private async Task<decimal> SumAsAdminAsync(string sql, Guid value)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("value", value);
        return Convert.ToDecimal(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<long> CountAsAppAsync(Guid tenantId, string sql, Guid value) =>
        await ScalarAsync(fixture.AppBuilder().ConnectionString, tenantId, sql, value);

    private static async Task<long> ScalarAsync(
        string connectionString,
        Guid? tenantId,
        string sql,
        Guid? value)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        if (tenantId is { } tenant)
        {
            await using var setTenant = connection.CreateCommand();
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (value is { } bound)
        {
            command.Parameters.AddWithValue("value", bound);
        }

        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task SeedClosedPeriodAsync(TenantId tenant, Guid projectId, int year, int month)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO cost.cost_periods
                (id, tenant_id, project_id, year, month, status, snapshot_version, created_at, updated_at)
            VALUES
                (@id, @tenantId, @projectId, @year, @month, 'closed', 0, now(), now())
            ON CONFLICT (tenant_id, project_id, year, month)
            DO UPDATE SET status = 'closed', updated_at = now();
            """;
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("tenantId", tenant.Value);
        cmd.Parameters.AddWithValue("projectId", projectId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task SeedLatePostingPolicyAsync(Guid tenantId, string policy)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO cost.cost_settings
                (id, tenant_id, late_posting_policy, created_at, updated_at)
            VALUES
                (@id, @tenantId, @policy, now(), now())
            ON CONFLICT (tenant_id)
            DO UPDATE SET late_posting_policy = EXCLUDED.late_posting_policy, updated_at = now();
            """;
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        cmd.Parameters.AddWithValue("policy", policy);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task SeedTenantRowAsync(Guid tenantId, string baseCurrency)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.tenants
                (id, code, name_ar, name_en, status, plan_code, base_currency, time_zone, default_locale, country_code, permissions_version)
            VALUES
                (@id, @code, 'شركة', 'Company', 'active', 'enterprise', @currency, 'Africa/Cairo', 'ar', 'EG', 1)
            ON CONFLICT (id) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("id", tenantId);
        cmd.Parameters.AddWithValue("code", "cst208b-" + tenantId.ToString("N")[^8..]);
        cmd.Parameters.AddWithValue("currency", baseCurrency);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;
        public bool IsAuthenticated => false;
    }
}
