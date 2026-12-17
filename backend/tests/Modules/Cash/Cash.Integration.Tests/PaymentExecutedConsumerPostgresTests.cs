using Construction.Cash.Contracts;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Integration.Inbound;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Cash.Infrastructure.Persistence.Repositories;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Procurement.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>
/// CSH-201 + CSH-202 PostgreSQL proof: <see cref="PaymentExecutedConsumer"/> consumes
/// <c>procurement.payment.executed.v1</c>, accumulates <c>PaidAmountBase</c> using <c>CashAmount</c>,
/// supports partial payments, reversals, duplicate/out-of-order handling, tenant RLS, and marks
/// <c>cash.forecast_dirty_state</c> so 13-week forecast recalculation reflects remaining unpaid outflow.
/// </summary>
public sealed class PaymentExecutedConsumerPostgresTests(CashPostgresFixture fixture)
    : IClassFixture<CashPostgresFixture>
{
    private static readonly FixedClock Clock =
        new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));

    private static readonly DateOnly PostedDueDate = new(2027, 1, 10);
    private static readonly DateOnly ForecastStartWeek = new(2026, 12, 12);

    [CashPostgresFact]
    public async Task PaymentExecuted_FullPayment_MarksPaid_AndClearsForecastOutflow()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var postedHandler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var paymentHandler = provider.GetRequiredService<IEventHandler<PaymentExecutedV1>>();

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        await postedHandler.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, 1500m, actorId));
        var before = await ComputeForecastTotalOutflowAsync(provider, tenantId, projectId);
        Assert.Equal(1500m, before);

        var payEvt = CreatePaymentEnvelope(tenantId, projectId, invoiceId, cashAmount: 1500m, paidExVat: 1304.35m, actorId: actorId);
        await paymentHandler.HandleAsync(payEvt);

        var row = await ReadPayablePaymentStateAsync(tenantId, invoiceId);
        Assert.True(row.Paid);
        Assert.Equal(PayableStatuses.Paid, row.Status);
        Assert.Equal(1500m, row.PaidAmountBase);
        Assert.Equal(ForecastDirtyReasons.PayablePaid, await ReadDirtyReasonAsync(tenantId, projectId));
        Assert.Equal(1, await CountProcessedAsync(payEvt.EventId));

        var after = await ComputeForecastTotalOutflowAsync(provider, tenantId, projectId);
        Assert.Equal(0m, after);
    }

    [CashPostgresFact]
    public async Task PaymentExecuted_PartialThenFinal_AccumulatesCashAmount_AndReducesForecastOutflow()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var postedHandler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var paymentHandler = provider.GetRequiredService<IEventHandler<PaymentExecutedV1>>();

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await postedHandler.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, 1000m, Guid.NewGuid()));

        await paymentHandler.HandleAsync(CreatePaymentEnvelope(
            tenantId, projectId, invoiceId, cashAmount: 400m, paidExVat: 347.83m, paymentNo: "PAY-001"));

        var partial = await ReadPayablePaymentStateAsync(tenantId, invoiceId);
        Assert.False(partial.Paid);
        Assert.Equal(PayableStatuses.PartlyPaid, partial.Status);
        Assert.Equal(400m, partial.PaidAmountBase);
        Assert.Equal(600m, await ComputeForecastTotalOutflowAsync(provider, tenantId, projectId));

        await paymentHandler.HandleAsync(CreatePaymentEnvelope(
            tenantId, projectId, invoiceId, cashAmount: 600m, paidExVat: 521.74m, paymentNo: "PAY-002"));

        var final = await ReadPayablePaymentStateAsync(tenantId, invoiceId);
        Assert.True(final.Paid);
        Assert.Equal(PayableStatuses.Paid, final.Status);
        Assert.Equal(1000m, final.PaidAmountBase);
        Assert.Equal(0m, await ComputeForecastTotalOutflowAsync(provider, tenantId, projectId));
    }

    [CashPostgresFact]
    public async Task PaymentExecuted_Reversal_RestoresPayableStatusAndForecastOutflow()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var postedHandler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var paymentHandler = provider.GetRequiredService<IEventHandler<PaymentExecutedV1>>();

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await postedHandler.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, 1000m, Guid.NewGuid()));
        await paymentHandler.HandleAsync(CreatePaymentEnvelope(tenantId, projectId, invoiceId, 1000m, 869.57m));
        Assert.Equal(0m, await ComputeForecastTotalOutflowAsync(provider, tenantId, projectId));

        await paymentHandler.HandleAsync(CreatePaymentEnvelope(
            tenantId, projectId, invoiceId, 1000m, 869.57m, reversal: true));

        var row = await ReadPayablePaymentStateAsync(tenantId, invoiceId);
        Assert.False(row.Paid);
        Assert.Equal(PayableStatuses.Matched, row.Status);
        Assert.Null(row.PaidAmountBase);
        Assert.Equal(ForecastDirtyReasons.PayableReversed, await ReadDirtyReasonAsync(tenantId, projectId));
        Assert.Equal(1000m, await ComputeForecastTotalOutflowAsync(provider, tenantId, projectId));
    }

    [CashPostgresFact]
    public async Task PaymentExecuted_DuplicateEventId_IsIdempotent()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var postedHandler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var paymentHandler = provider.GetRequiredService<IEventHandler<PaymentExecutedV1>>();

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await postedHandler.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, 1000m, Guid.NewGuid()));
        var payEvt = CreatePaymentEnvelope(tenantId, projectId, invoiceId, 400m, 347.83m);

        await paymentHandler.HandleAsync(payEvt);
        await paymentHandler.HandleAsync(payEvt);

        var row = await ReadPayablePaymentStateAsync(tenantId, invoiceId);
        Assert.Equal(400m, row.PaidAmountBase);
        Assert.Equal(PayableStatuses.PartlyPaid, row.Status);
        Assert.Equal(1, await CountProcessedAsync(payEvt.EventId));
    }

    [CashPostgresFact]
    public async Task PaymentExecuted_OutOfOrderBeforeInvoicePosted_ThrowsForRetryAndWritesNothing()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var paymentHandler = provider.GetRequiredService<IEventHandler<PaymentExecutedV1>>();

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var payEvt = CreatePaymentEnvelope(tenantId, projectId, invoiceId, 500m, 434.78m);

        await Assert.ThrowsAsync<InvalidOperationException>(() => paymentHandler.HandleAsync(payEvt));
        Assert.Equal(0, await CountProcessedAsync(payEvt.EventId));
        Assert.Null(await ReadDirtyReasonAsync(tenantId, projectId));
    }

    [CashPostgresFact]
    public async Task PaymentExecuted_TenantIsolation_ViaAppRole()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var postedHandler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var paymentHandler = provider.GetRequiredService<IEventHandler<PaymentExecutedV1>>();

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var projectA = Guid.NewGuid();
        var invoiceA = Guid.NewGuid();

        await postedHandler.HandleAsync(CreatePostedEnvelope(tenantA, projectA, invoiceA, 800m, Guid.NewGuid()));
        await paymentHandler.HandleAsync(CreatePaymentEnvelope(tenantA, projectA, invoiceA, 800m, 695.65m));

        Assert.Equal(1, await CountDirtyViaAppRoleAsync(tenantA));
        Assert.Equal(0, await CountDirtyViaAppRoleAsync(tenantB));
    }

    private ServiceProvider BuildProvider()
    {
        var tenantContext = new SettableTenantContext();
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton(tenantContext);
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddDbContext<CashDbContext>(o => o
            .UseNpgsql(fixture.AdminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IPayableRepository>(sp => new PayableRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<IReceivableRepository>(sp => new ReceivableRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<IForecastDirtyTracker, ForecastDirtyTracker>();
        services.AddScoped<IForecastDirtyRepository>(sp => new ForecastDirtyRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<IForecastSettingsRepository>(sp => new ForecastSettingsRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<ICashForecastProjectDirectory, StubProjectDirectory>();
        services.AddScoped<ICashForecastService, CashForecastService>();
        services.AddSingleton<IProcessedEventStore>(new DbProcessedEventStore(async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AdminConnectionString);
            await conn.OpenAsync(ct);
            return conn;
        }));
        services.AddSingleton<IEventHandler<SupplierInvoicePostedV1>, SupplierInvoicePostedConsumer>();
        services.AddSingleton<IEventHandler<PaymentExecutedV1>, PaymentExecutedConsumer>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private async Task<decimal> ComputeForecastTotalOutflowAsync(ServiceProvider provider, Guid tenantId, Guid projectId)
    {
        var _ = provider;
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));
        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var db = new CashDbContext(options, tenantContext);
        var svc = new CashForecastService(db, tenantContext, Clock);
        var forecast = await svc.GetForecastAsync(tenantId, projectId, ForecastStartWeek, 13, ct: CancellationToken.None);
        return forecast.Positions.Sum(p => p.ExpectedOutflows);
    }

    private async Task<(bool Paid, string Status, decimal? PaidAmountBase)> ReadPayablePaymentStateAsync(Guid tenantId, Guid invoiceId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT paid, status, paid_amount_base FROM cash.payables WHERE tenant_id = @t AND source_id = @s;";
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("s", invoiceId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetBoolean(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetDecimal(2));
    }

    private async Task<string?> ReadDirtyReasonAsync(Guid tenantId, Guid projectId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT reason FROM cash.forecast_dirty_state WHERE tenant_id = @t AND project_id = @p;";
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("p", projectId);
        return await cmd.ExecuteScalarAsync() as string;
    }

    private async Task<long> CountDirtyViaAppRoleAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var set = conn.CreateCommand())
        {
            set.Transaction = tx;
            set.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
            set.Parameters.AddWithValue("tid", tenantId.ToString());
            await set.ExecuteNonQueryAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM cash.forecast_dirty_state;";
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await tx.CommitAsync();
        return count;
    }

    private async Task<long> CountProcessedAsync(Guid eventId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.processed_events WHERE event_id = @id;";
        cmd.Parameters.AddWithValue("id", eventId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static EventEnvelope<SupplierInvoicePostedV1> CreatePostedEnvelope(
        Guid tenantId, Guid projectId, Guid invoiceId, decimal totalAmount, Guid actorId) =>
        new(
            EventId: Guid.CreateVersion7(),
            Type: SupplierInvoicePostedV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: actorId == Guid.Empty ? null : actorId,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new SupplierInvoicePostedV1(
                SupplierInvoiceId: invoiceId,
                InvoiceNumber: "INV-100",
                ProjectId: projectId,
                SupplierId: Guid.NewGuid(),
                PurchaseOrderId: Guid.NewGuid(),
                TotalAmount: totalAmount,
                Currency: "SAR",
                InvoiceDate: PostedDueDate.AddDays(-20),
                DueDate: PostedDueDate));

    private static EventEnvelope<PaymentExecutedV1> CreatePaymentEnvelope(
        Guid tenantId, Guid projectId, Guid invoiceId,
        decimal cashAmount, decimal paidExVat,
        string paymentNo = "PAY-001", bool reversal = false, Guid? actorId = null) =>
        new(
            EventId: Guid.CreateVersion7(),
            Type: PaymentExecutedV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: actorId,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new PaymentExecutedV1(
                PaymentId: Guid.CreateVersion7(),
                PaymentNumber: paymentNo,
                ExecutedDate: new DateOnly(2026, 12, 16),
                BankReference: "BNK-1",
                Amount: cashAmount,
                Currency: "SAR",
                Allocations:
                [
                    new PaymentExecutedAllocationV1(invoiceId, projectId, null, cashAmount, 1m, paidExVat)
                ],
                Reversal: reversal));

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class StubProjectDirectory : ICashForecastProjectDirectory
    {
        public Task<IReadOnlyList<Guid>> GetOpenProjectIdsAsync(
            Guid tenantId, int skip, int take, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);
    }
}
