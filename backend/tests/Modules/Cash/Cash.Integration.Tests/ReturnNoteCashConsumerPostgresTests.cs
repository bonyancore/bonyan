using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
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
/// PRC-409 / CSH-201 PostgreSQL proof: posted return notes create a supplier-return receivable
/// that changes the cash forecast balance, duplicate delivery stays idempotent, and cancelling
/// the return removes the receivable so the balance returns to its previous value.
/// </summary>
public sealed class ReturnNoteCashConsumerPostgresTests(CashPostgresFixture fixture)
    : IClassFixture<CashPostgresFixture>
{
    private static readonly FixedClock Clock =
        new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));

    private static readonly DateOnly ForecastStartWeek = new(2026, 12, 12); // Saturday
    private static readonly DateOnly ReturnDate = new(2026, 12, 16);

    [CashPostgresFact]
    public async Task ReturnNotePosted_CreatesReceivableAndImprovesForecast_AndCancelRemovesIt()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<ReturnNotePostedV1>>();
        var cancelled = provider.GetRequiredService<IEventHandler<ReturnNoteCancelledV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var returnNoteId = Guid.NewGuid();

        var postedEnvelope = CreatePostedEnvelope(tenantId, projectId, returnNoteId, Guid.NewGuid(), 300m);
        await posted.HandleAsync(postedEnvelope);

        var receivable = await ReadReceivableAsync(tenantId, returnNoteId);
        Assert.NotNull(receivable);
        Assert.Equal("supplier_return", receivable!.Value.SourceType);
        Assert.Equal(300m, receivable.Value.AmountBase);
        Assert.Equal("SAR", receivable.Value.Currency);
        Assert.Equal(ReturnDate, receivable.Value.ExpectedDate);
        Assert.False(receivable.Value.Received);
        Assert.Equal("receivable.created", await ReadDirtyReasonAsync(tenantId, projectId));

        // Same event id is ignored; a different event id for the same return does not duplicate the row.
        await posted.HandleAsync(postedEnvelope);
        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, returnNoteId, Guid.NewGuid(), 300m));
        Assert.Equal(1, await CountReceivablesAsync(tenantId, returnNoteId));

        await RefreshDirtyForecastAsync(tenantId, projectId);
        var withReturn = await GetForecastAsync(tenantId, projectId);
        Assert.Equal(300m, withReturn.Positions.Sum(p => p.ExpectedInflows));
        Assert.Equal(300m, withReturn.LowestBalance);

        var cancelEnvelope = CreateCancelledEnvelope(tenantId, projectId, returnNoteId, Guid.NewGuid(), 300m);
        await cancelled.HandleAsync(cancelEnvelope);
        await cancelled.HandleAsync(cancelEnvelope);

        Assert.Equal(0, await CountReceivablesAsync(tenantId, returnNoteId));
        Assert.Equal("payable.reversed", await ReadDirtyReasonAsync(tenantId, projectId));

        await RefreshDirtyForecastAsync(tenantId, projectId);
        var afterCancel = await GetForecastAsync(tenantId, projectId);
        Assert.Equal(0m, afterCancel.Positions.Sum(p => p.ExpectedInflows));
        Assert.Equal(0m, afterCancel.LowestBalance);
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
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IPayableRepository>(sp =>
            new PayableRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<IReceivableRepository>(sp =>
            new ReceivableRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<IForecastDirtyTracker, ForecastDirtyTracker>();
        services.AddSingleton<IProcessedEventStore>(new DbProcessedEventStore(async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AdminConnectionString);
            await conn.OpenAsync(ct);
            return conn;
        }));
        services.AddSingleton<IEventHandler<ReturnNotePostedV1>, ReturnNotePostedCashConsumer>();
        services.AddSingleton<IEventHandler<ReturnNoteCancelledV1>, ReturnNoteCancelledCashConsumer>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static EventEnvelope<ReturnNotePostedV1> CreatePostedEnvelope(
        Guid tenantId, Guid projectId, Guid returnNoteId, Guid actorId, decimal amount) =>
        new(
            EventId: Guid.CreateVersion7(),
            Type: ReturnNotePostedV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: actorId == Guid.Empty ? null : actorId,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new ReturnNotePostedV1(
                ReturnNoteId: returnNoteId,
                ReturnNumber: "RTN-0001",
                GoodsReceiptId: Guid.NewGuid(),
                PurchaseOrderId: Guid.NewGuid(),
                ProjectId: projectId,
                SupplierId: Guid.NewGuid(),
                ReturnDate: ReturnDate,
                Reason: "damaged goods",
                TotalAmount: amount,
                Currency: "SAR",
                Lines: []));

    private static EventEnvelope<ReturnNoteCancelledV1> CreateCancelledEnvelope(
        Guid tenantId, Guid projectId, Guid returnNoteId, Guid actorId, decimal amount) =>
        new(
            EventId: Guid.CreateVersion7(),
            Type: ReturnNoteCancelledV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: actorId == Guid.Empty ? null : actorId,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new ReturnNoteCancelledV1(
                ReturnNoteId: returnNoteId,
                ReturnNumber: "RTN-0001",
                GoodsReceiptId: Guid.NewGuid(),
                PurchaseOrderId: Guid.NewGuid(),
                ProjectId: projectId,
                SupplierId: Guid.NewGuid(),
                Reason: "entered by mistake",
                TotalAmount: amount,
                Currency: "SAR",
                Lines: []));

    private CashDbContext CreateForecastDb(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new CashDbContext(options, TenantContext(tenantId));
    }

    private static SettableTenantContext TenantContext(Guid tenantId)
    {
        var context = new SettableTenantContext();
        context.SetTenant(new TenantId(tenantId));
        return context;
    }

    private async Task RefreshDirtyForecastAsync(Guid tenantId, Guid projectId)
    {
        await using var db = CreateForecastDb(tenantId);
        var due = await new ForecastDirtyRepository(db)
            .GetDueAsync(tenantId, Clock.UtcNow, null, null, 100);
        var item = Assert.Single(due, d => d.ProjectId == projectId);
        var service = new CashForecastService(db, TenantContext(tenantId), Clock);
        Assert.True(await service.RefreshDirtyForecastAsync(
            tenantId, projectId, ForecastStartWeek, 13, 0m, Clock.UtcNow, item.Version));
    }

    private async Task<CashForecastView> GetForecastAsync(Guid tenantId, Guid projectId)
    {
        await using var db = CreateForecastDb(tenantId);
        var service = new CashForecastService(db, TenantContext(tenantId), Clock);
        return await service.GetForecastAsync(tenantId, projectId, ForecastStartWeek, 13);
    }

    private async Task<(string SourceType, decimal AmountBase, string Currency, DateOnly ExpectedDate, bool Received)?> ReadReceivableAsync(
        Guid tenantId, Guid returnNoteId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT source_type, amount_base, currency, expected_date, received
            FROM cash.receivables
            WHERE tenant_id = @t AND source_id = @s AND source_type = 'supplier_return';
            """;
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("s", returnNoteId);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;
        return (reader.GetString(0), reader.GetDecimal(1), reader.GetString(2),
            reader.GetFieldValue<DateOnly>(3), reader.GetBoolean(4));
    }

    private async Task<long> CountReceivablesAsync(Guid tenantId, Guid returnNoteId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM cash.receivables
            WHERE tenant_id = @t AND source_id = @s AND source_type = 'supplier_return';
            """;
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("s", returnNoteId);
        return (long)(await cmd.ExecuteScalarAsync())!;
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

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }
}
