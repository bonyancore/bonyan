using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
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
/// CSH-201 PostgreSQL proof: payable write and platform.processed_events share one transaction.
/// </summary>
public sealed class SupplierInvoiceMatchedConsumerPostgresTests(CashPostgresFixture fixture)
    : IClassFixture<CashPostgresFixture>
{
    private static readonly FixedClock Clock =
        new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));

    [CashPostgresFact]
    public async Task Commit_WritesPayableAndProcessedEventTogether()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var envelope = CreateEnvelope(tenantId, projectId, invoiceId, actorId);

        await handler.HandleAsync(envelope);

        Assert.Equal(1, await CountPayablesAsync(tenantId));
        Assert.Equal(1, await CountProcessedAsync(envelope.EventId));
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT created_by, due_date, amount_base FROM cash.payables WHERE tenant_id = @t AND source_id = @s;";
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("s", invoiceId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(actorId, reader.GetGuid(0));
        Assert.Equal(DateOnly.FromDateTime(Clock.UtcNow.UtcDateTime.AddDays(30)), reader.GetFieldValue<DateOnly>(1));
        Assert.Equal(1500.50m, reader.GetDecimal(2));
    }

    [CashPostgresFact]
    public async Task Duplicate_Delivery_SameEventId_IsIgnored()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantId = Guid.NewGuid();
        var envelope = CreateEnvelope(tenantId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await handler.HandleAsync(envelope);
        await handler.HandleAsync(envelope);

        Assert.Equal(1, await CountPayablesAsync(tenantId));
        Assert.Equal(1, await CountProcessedAsync(envelope.EventId));
    }

    [CashPostgresFact]
    public async Task Failure_After_PayableInsert_RollsBackBothPayableAndProcessedEvent()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider(failingRepository: true);
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantId = Guid.NewGuid();
        var envelope = CreateEnvelope(tenantId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(envelope));

        Assert.Equal(0, await CountPayablesAsync(tenantId));
        Assert.Equal(0, await CountProcessedAsync(envelope.EventId));
    }

    [CashPostgresFact]
    public async Task Reversal_RemovesExistingPayable()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await handler.HandleAsync(CreateEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));
        Assert.Equal(1, await CountPayablesAsync(tenantId));

        var reversal = CreateEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid(),
            newEventId: Guid.NewGuid(), status: "cancelled", reversal: true);
        await handler.HandleAsync(reversal);

        Assert.Equal(0, await CountPayablesAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task Concurrent_DifferentEventIds_CreateOnlyOnePayable()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        var e1 = CreateEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid());
        var e2 = CreateEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid());

        await Task.WhenAll(handler.HandleAsync(e1), handler.HandleAsync(e2));

        Assert.Equal(1, await CountPayablesAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task TenantB_CannotRead_TenantA_Payables_ThroughAppRole()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await handler.HandleAsync(CreateEnvelope(tenantA, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal(1, await CountPayablesViaAppRoleAsync(tenantA));
        Assert.Equal(0, await CountPayablesViaAppRoleAsync(tenantB));
    }

    private ServiceProvider BuildProvider(bool failingRepository = false)
    {
        var tenantContext = new SettableTenantContext();
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton(tenantContext);
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddDbContext<CashDbContext>(o => o
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention());
        if (failingRepository)
            services.AddScoped<IPayableRepository, ThrowAfterAddRepository>();
        else
            services.AddScoped<IPayableRepository>(sp =>
                new PayableRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddSingleton<IProcessedEventStore>(new DbProcessedEventStore(async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AdminConnectionString);
            await conn.OpenAsync(ct);
            return conn;
        }));
        services.AddSingleton<IEventHandler<SupplierInvoiceMatchedV1>, SupplierInvoiceMatchedConsumer>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static EventEnvelope<SupplierInvoiceMatchedV1> CreateEnvelope(
        Guid tenantId, Guid projectId, Guid invoiceId, Guid actorId,
        Guid? newEventId = null, string status = "matched", bool reversal = false) =>
        new(
            EventId: newEventId ?? Guid.CreateVersion7(),
            Type: SupplierInvoiceMatchedV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: actorId == Guid.Empty ? null : actorId,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new SupplierInvoiceMatchedV1(
                SupplierInvoiceId: invoiceId,
                InvoiceNumber: "INV-1",
                SupplierInvoiceNumber: "SUP-INV-1",
                ProjectId: projectId,
                SupplierId: Guid.NewGuid(),
                PurchaseOrderId: Guid.NewGuid(),
                TotalAmount: 1500.50m,
                Currency: "SAR",
                Status: status,
                Lines: [],
                Reversal: reversal));

    private async Task<long> CountPayablesAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM cash.payables WHERE tenant_id = @t;";
        cmd.Parameters.AddWithValue("t", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountPayablesViaAppRoleAsync(Guid tenantId)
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
        cmd.CommandText = "SELECT COUNT(*) FROM cash.payables;";
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await tx.CommitAsync();
        return count;
    }

    private async Task<long> CountProcessedAsync(Guid eventId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.processed_events WHERE event_id = @e;";
        cmd.Parameters.AddWithValue("e", eventId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class ThrowAfterAddRepository(CashDbContext db) : IPayableRepository
    {
        public Task<Payable?> GetAsync(Guid tenantId, Guid id, CancellationToken ct = default) =>
            db.Payables.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, ct);

        public Task<Payable?> FindBySourceAsync(Guid tenantId, Guid sourceId, string sourceType, CancellationToken ct = default) =>
            db.Payables.FirstOrDefaultAsync(
                p => p.TenantId == tenantId && p.SourceId == sourceId && p.SourceType == sourceType, ct);

        public async Task AddAsync(Payable payable, CancellationToken ct = default)
        {
            db.Payables.Add(payable);
            await db.SaveChangesAsync(ct);
            throw new InvalidOperationException("Simulated consumer failure after payable insert.");
        }

        public Task UpdateAsync(Payable payable, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(Payable payable, CancellationToken ct = default) => Task.CompletedTask;
    }
}
