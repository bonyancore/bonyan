using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Jobs;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>
/// CSH-208: real PostgreSQL job execution, override-aware detection, same-day dedupe and
/// cross-tenant RLS under role app.
/// </summary>
public sealed class CashScheduledAlertPostgresTests(CashPostgresFixture fixture) : IClassFixture<CashPostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 7, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 27);
    private static readonly IClock Clock = new SystemClock(new FixedTimeProvider(Now));

    [CashPostgresFact]
    public async Task Job_detects_effective_overdue_alerts_dedupes_repeat_run_and_isolates_rls()
    {
        if (!fixture.Enabled) return;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var viewer = Guid.NewGuid();
        var clock = new FixedTimeProvider(Now);

        // Tenant A: one overdue receivable, one extended by override (must not alert),
        // one received and one written off (must not alert).
        var overdueReceivable = BuildReceivable(tenantA, actorId, Today.AddDays(-10));
        var extendedReceivable = BuildReceivable(tenantA, actorId, Today.AddDays(-10));
        var receivedReceivable = BuildReceivable(tenantA, actorId, Today.AddDays(-10));
        receivedReceivable.MarkReceived(Today.AddDays(-3), 1000m, actorId, Clock);
        var writtenOffReceivable = BuildReceivable(tenantA, actorId, Today.AddDays(-15));
        writtenOffReceivable.ApplyWriteOff(Today.AddDays(-1), 1000m, "Uncollectible", actorId, Now);

        // Receivable override moves the effective expected date into the future.
        var futureOverride = ReceivableDateOverride.Create(
            tenantA, extendedReceivable.ProjectId, extendedReceivable.Id,
            extendedReceivable.ExpectedDate, Today.AddDays(5), "Client extension", actorId, Now);

        var duePayable = BuildPayable(tenantA, actorId, Today.AddDays(3));
        var overduePayable = BuildPayable(tenantA, actorId, Today.AddDays(-2));
        var outsideWindowPayable = BuildPayable(tenantA, actorId, Today.AddDays(8));
        var paidPayable = BuildPayable(tenantA, actorId, Today.AddDays(-1));
        paidPayable.MarkPaid(Today, 1000m, actorId, Clock);
        var disputedPayable = BuildPayable(tenantA, actorId, Today.AddDays(-1));
        disputedPayable.MarkDisputed("Price mismatch", actorId, Clock);

        var dueCheque = BuildCheque(tenantA, actorId, Today.AddDays(5));
        var outsideWindowCheque = BuildCheque(tenantA, actorId, Today.AddDays(8));
        var clearedCheque = BuildCheque(tenantA, actorId, Today.AddDays(-1));
        clearedCheque.MarkCleared(Today, null, actorId, Clock);

        // Tenant B has its own overdue receivable to prove RLS isolation.
        var tenantBReceivable = BuildReceivable(tenantB, actorId, Today.AddDays(-4));

        await using (var seed = BuildContext(tenantA))
        {
            seed.Receivables.AddRange(
                overdueReceivable, extendedReceivable, receivedReceivable, writtenOffReceivable);
            seed.ReceivableDateOverrides.Add(futureOverride);
            seed.Payables.AddRange(duePayable, overduePayable, outsideWindowPayable, paidPayable, disputedPayable);
            seed.Cheques.AddRange(dueCheque, outsideWindowCheque, clearedCheque);
            await seed.SaveChangesAsync();
        }

        await using (var seedB = BuildContext(tenantB))
        {
            seedB.Receivables.Add(tenantBReceivable);
            await seedB.SaveChangesAsync();
        }

        // The migration must seed all three templates in both locales.
        Assert.Equal(2L, await CountTemplatesAsync(CashScheduledAlertJob.TemplateReceivableOverdue));
        Assert.Equal(2L, await CountTemplatesAsync(CashScheduledAlertJob.TemplatePayableDue));
        Assert.Equal(2L, await CountTemplatesAsync(CashScheduledAlertJob.TemplateChequeDue));

        var sender = new CapturingSender();
        var audience = new FakeAudience(viewer);
        await using var provider = BuildProvider(clock, sender, audience);
        var configuration = provider.GetRequiredService<IConfiguration>();
        var job = new CashScheduledAlertJob(
            provider.GetRequiredService<IServiceScopeFactory>(), configuration, clock);

        await job.RunAsync(new JobContext(TenantId.From(tenantA), Guid.CreateVersion7(), Clock), CancellationToken.None);

        // 1 overdue receivable + 2 payables (due soon and overdue) + 1 cheque = 4 alerts.
        Assert.Equal(4, sender.Intents.Count);
        Assert.Single(sender.Intents, i => i.TemplateCode == CashScheduledAlertJob.TemplateReceivableOverdue);
        Assert.Equal(2, sender.Intents.Count(i => i.TemplateCode == CashScheduledAlertJob.TemplatePayableDue));
        Assert.Single(sender.Intents, i => i.TemplateCode == CashScheduledAlertJob.TemplateChequeDue);
        Assert.Contains(audience.Permissions, p => p == "cash.receivable.view");
        Assert.Contains(audience.Permissions, p => p == "cash.payable.view");
        Assert.Contains(audience.Permissions, p => p == "cash.cheque.view");
        Assert.All(sender.Intents, i => Assert.NotNull(i.DedupeKey));

        var overdueIntent = sender.Intents.Single(i => i.TemplateCode == CashScheduledAlertJob.TemplateReceivableOverdue);
        Assert.Equal(overdueReceivable.Id, overdueIntent.EntityId);
        Assert.Equal(10, overdueIntent.Parameters["daysOverdue"]);
        Assert.Equal("2026-12-17", overdueIntent.Parameters["dueDate"]);

        // Re-running the same tenant-local day must not enqueue duplicates or new claims.
        await job.RunAsync(new JobContext(TenantId.From(tenantA), Guid.CreateVersion7(), Clock), CancellationToken.None);
        Assert.Equal(4, sender.Intents.Count);
        Assert.Equal(4L, await CountDeliveriesAsync(tenantA));

        // Running for tenant B alerts only its receivable.
        await job.RunAsync(new JobContext(TenantId.From(tenantB), Guid.CreateVersion7(), Clock), CancellationToken.None);
        Assert.Equal(5, sender.Intents.Count);
        Assert.Equal(1L, await CountDeliveriesAsync(tenantB));

        // RLS under role app: each tenant sees only its own delivery rows.
        await using var app = new NpgsqlConnection(fixture.AppConnectionString);
        await app.OpenAsync();

        await using (var tx = await app.BeginTransactionAsync())
        {
            await SetTenantAsync(app, tx, tenantA);
            Assert.Equal(4L, await CountVisibleDeliveriesAsync(app, tx));
            Assert.Equal(0L, await CountVisibleDeliveriesAsync(app, tx, tenantB));
            await tx.CommitAsync();
        }

        await using (var tx = await app.BeginTransactionAsync())
        {
            await SetTenantAsync(app, tx, tenantB);
            Assert.Equal(1L, await CountVisibleDeliveriesAsync(app, tx));
            Assert.Equal(0L, await CountVisibleDeliveriesAsync(app, tx, tenantA));
            await tx.CommitAsync();
        }
    }

    private static Receivable BuildReceivable(Guid tenantId, Guid actorId, DateOnly expectedDate) =>
        Receivable.Create(
            tenantId, Guid.NewGuid(), "payment_certificate", Guid.NewGuid(), 1,
            expectedDate, 1000m, "EGP", 80, actorId, Clock);

    private static Payable BuildPayable(Guid tenantId, Guid actorId, DateOnly dueDate) =>
        Payable.Create(
            tenantId, Guid.NewGuid(), "supplier_invoice", Guid.NewGuid(), 1,
            dueDate, 1000m, "EGP", actorId, Clock);

    private static Cheque BuildCheque(Guid tenantId, Guid actorId, DateOnly dueDate) =>
        Cheque.Create(
            tenantId, Guid.NewGuid(), null, Cheque.DirectionIssued,
            $"CHQ-{Guid.NewGuid():N}"[..16], "Bank A", "Supplier A", null,
            1000m, "EGP", Today.AddDays(-30), dueDate, null, null, null, actorId, Clock);

    private CashDbContext BuildContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));
        return new CashDbContext(options, tenantContext);
    }

    private ServiceProvider BuildProvider(
        TimeProvider timeProvider,
        CapturingSender sender,
        FakeAudience audience)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString,
                [CashScheduledAlertJob.PayableReminderDaysKey] = "7",
                [CashScheduledAlertJob.ChequeReminderDaysKey] = "7"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        var tenantContext = new SettableTenantContext();
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddSingleton<INotificationAudienceResolver>(audience);
        services.AddSingleton<INotificationSender>(sender);
        services.AddScoped(_ =>
        {
            var options = new DbContextOptionsBuilder<CashDbContext>()
                .UseNpgsql(fixture.AdminConnectionString,
                    n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
                .UseSnakeCaseNamingConvention()
                .Options;
            return new CashDbContext(options, tenantContext);
        });
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private async Task<long> CountDeliveriesAsync(Guid tenantId)
    {
        await using var conn = await fixture.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT COUNT(*) FROM cash.scheduled_alert_deliveries WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountTemplatesAsync(string code)
    {
        await using var conn = await fixture.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM platform.notification_templates
            WHERE tenant_id IS NULL AND code = @code AND status = 'active'
              AND locale IN ('en', 'ar') AND channel = 'in_app';
            """;
        cmd.Parameters.AddWithValue("code", code);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task SetTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
        cmd.Parameters.AddWithValue("tid", tenantId.ToString());
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountVisibleDeliveriesAsync(NpgsqlConnection conn, NpgsqlTransaction tx)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM cash.scheduled_alert_deliveries;";
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<long> CountVisibleDeliveriesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantFilter)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            "SELECT COUNT(*) FROM cash.scheduled_alert_deliveries WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantFilter);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CapturingSender : INotificationSender
    {
        public List<NotificationIntent> Intents { get; } = [];

        public Task<NotificationResult> EnqueueAsync(
            NotificationIntent intent,
            CancellationToken cancellationToken = default)
        {
            Intents.Add(intent);
            return Task.FromResult(new NotificationResult(
                NotificationOutcome.Created, intent.Recipients.Count, 0, 0, []));
        }
    }

    private sealed class FakeAudience(Guid userId) : INotificationAudienceResolver
    {
        public List<string> Permissions { get; } = [];

        public Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
            Guid tenantId,
            string permissionCode,
            CancellationToken cancellationToken = default)
        {
            Permissions.Add(permissionCode);
            return Task.FromResult<IReadOnlyList<Guid>>([userId]);
        }
    }
}
