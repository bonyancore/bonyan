using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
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
/// CSH-201 PostgreSQL proof: posted/matched/disputed supplier invoice consumers write the payable
/// with the real due date, share one transaction with platform.processed_events, and handle
/// reversal and dispute/restore per BR-CSH-21.
/// </summary>
public sealed class SupplierInvoiceMatchedConsumerPostgresTests(CashPostgresFixture fixture)
    : IClassFixture<CashPostgresFixture>
{
    private static readonly FixedClock Clock =
        new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));

    private static readonly DateOnly PostedDueDate = new(2027, 1, 25);
    private static readonly DateOnly ForecastStartWeek = new(2026, 12, 12); // Saturday

    [CashPostgresFact]
    public async Task Posted_CreatesPayable_WithRealDueDate_AndProcessedEventTogether()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var envelope = CreatePostedEnvelope(tenantId, projectId, invoiceId, actorId);

        await handler.HandleAsync(envelope);

        Assert.Equal(1, await CountPayablesAsync(tenantId));
        Assert.Equal(1, await CountProcessedAsync(envelope.EventId));
        var row = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal(actorId, row.CreatedBy);
        Assert.Equal(PostedDueDate, row.DueDate);
        Assert.Equal(1500.50m, row.AmountBase);
        Assert.Equal("matched", row.Status);
        Assert.Equal(3, row.Priority); // 41 days until due -> normal (Spec 10 §4.2)
    }

    [CashPostgresFact]
    public async Task Posted_ReDelivery_UpdatesDueDate_AndDuplicateEventIdIsIgnored()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var envelope = CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid());

        await handler.HandleAsync(envelope);
        await handler.HandleAsync(envelope); // same event id -> ignored
        Assert.Equal(1, await CountProcessedAsync(envelope.EventId));

        var newDue = PostedDueDate.AddDays(10);
        await handler.HandleAsync(CreatePostedEnvelope(
            tenantId, projectId, invoiceId, Guid.NewGuid(), newEventId: Guid.NewGuid(), dueDate: newDue));

        Assert.Equal(1, await CountPayablesAsync(tenantId));
        var row = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal(newDue, row.DueDate);
    }

    [CashPostgresFact]
    public async Task Failure_After_PayableInsert_RollsBackBothPayableAndProcessedEvent()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider(failingRepository: true);
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantId = Guid.NewGuid();
        var envelope = CreatePostedEnvelope(tenantId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(envelope));

        Assert.Equal(0, await CountPayablesAsync(tenantId));
        Assert.Equal(0, await CountProcessedAsync(envelope.EventId));
    }

    [CashPostgresFact]
    public async Task MatchedReversal_RemovesExistingPayable()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var matched = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));
        Assert.Equal(1, await CountPayablesAsync(tenantId));

        var reversal = CreateMatchedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid(),
            newEventId: Guid.NewGuid(), status: "cancelled", reversal: true);
        await matched.HandleAsync(reversal);

        Assert.Equal(0, await CountPayablesAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task Dispute_FreezesPayable_AndLaterMatchedRestoresIt()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var matched = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var disputed = provider.GetRequiredService<IEventHandler<SupplierInvoiceDisputedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));

        await disputed.HandleAsync(CreateDisputedEnvelope(tenantId, projectId, invoiceId, "quantity mismatch"));
        var frozen = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal("disputed", frozen.Status);
        Assert.Equal("matched", frozen.PreviousStatus);
        Assert.Equal("quantity mismatch", frozen.DisputedReason);
        Assert.Equal("payable.disputed", await ReadDirtyReasonAsync(tenantId, projectId));

        await matched.HandleAsync(CreateMatchedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid(),
            newEventId: Guid.NewGuid()));
        var restored = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal("matched", restored.Status);
        Assert.Null(restored.PreviousStatus);
        Assert.Null(restored.DisputedReason);
        Assert.Equal("payable.restored", await ReadDirtyReasonAsync(tenantId, projectId));
    }

    [CashPostgresFact]
    public async Task ConcurrentPosted_DifferentEventIds_CreateOnlyOnePayable()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        var e1 = CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid());
        var e2 = CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid());

        await Task.WhenAll(handler.HandleAsync(e1), handler.HandleAsync(e2));

        Assert.Equal(1, await CountPayablesAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task DuplicateDisputedAndMatchedEvents_AreIdempotent_AndRestorePreservesStatus()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var matched = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var disputed = provider.GetRequiredService<IEventHandler<SupplierInvoiceDisputedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));

        // Same disputed event id delivered twice is processed once.
        var disputedEnvelope = CreateDisputedEnvelope(tenantId, projectId, invoiceId, "price mismatch");
        await disputed.HandleAsync(disputedEnvelope);
        await disputed.HandleAsync(disputedEnvelope);
        Assert.Equal(1, await CountProcessedAsync(disputedEnvelope.EventId));
        var frozen = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal("disputed", frozen.Status);
        Assert.Equal("matched", frozen.PreviousStatus);

        // Same matched event id delivered twice restores once and keeps matched status.
        var matchedEventId = Guid.NewGuid();
        var matchedEnvelope = CreateMatchedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid(),
            newEventId: matchedEventId);
        await matched.HandleAsync(matchedEnvelope);
        await matched.HandleAsync(matchedEnvelope);
        Assert.Equal(1, await CountProcessedAsync(matchedEventId));
        var restored = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal("matched", restored.Status);
        Assert.Equal(PostedDueDate, restored.DueDate);
        Assert.Null(restored.DisputedReason);

        // Same reversal event id delivered twice removes the payable once and is idempotent.
        var reversalEventId = Guid.NewGuid();
        var reversal = CreateMatchedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid(),
            newEventId: reversalEventId, status: "cancelled", reversal: true);
        await matched.HandleAsync(reversal);
        await matched.HandleAsync(reversal);
        Assert.Equal(1, await CountProcessedAsync(reversalEventId));
        Assert.Equal(0, await CountPayablesAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task PostedEvent_ThroughConsumer_AppearsInRefreshedForecast()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));
        Assert.Equal("payable.posted", await ReadDirtyReasonAsync(tenantId, projectId));

        await RefreshDirtyForecastAsync(tenantId, projectId);
        var view = await GetForecastAsync(tenantId, projectId);

        Assert.Equal(1500.50m, view.Positions.Sum(p => p.ExpectedOutflows));
        var week = Assert.Single(view.Positions, p => p.ExpectedOutflows > 0);
        Assert.Equal(1500.50m, week.ExpectedOutflows);
        Assert.True(week.WeekStarting <= PostedDueDate && PostedDueDate <= week.WeekStarting.AddDays(6));
        Assert.Equal(1, view.InputVersion);
        Assert.Equal(1, view.ConsumedDirtyVersion);
    }

    [CashPostgresFact]
    public async Task DisputedEvent_ThroughConsumer_ExcludesPayableFromRefreshedForecast()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var disputed = provider.GetRequiredService<IEventHandler<SupplierInvoiceDisputedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));
        await RefreshDirtyForecastAsync(tenantId, projectId);
        Assert.Equal(1500.50m, (await GetForecastAsync(tenantId, projectId))
            .Positions.Sum(p => p.ExpectedOutflows));

        await disputed.HandleAsync(CreateDisputedEnvelope(tenantId, projectId, invoiceId, "quantity mismatch"));
        Assert.Equal("payable.disputed", await ReadDirtyReasonAsync(tenantId, projectId));
        await RefreshDirtyForecastAsync(tenantId, projectId);

        var view = await GetForecastAsync(tenantId, projectId);
        Assert.Equal(0m, view.Positions.Sum(p => p.ExpectedOutflows));
        Assert.Equal(2, view.InputVersion);
        Assert.Equal(3, view.ConsumedDirtyVersion);
    }

    [CashPostgresFact]
    public async Task MatchedEvent_RestoresPayable_AndReturnsItToRefreshedForecast()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var matched = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var disputed = provider.GetRequiredService<IEventHandler<SupplierInvoiceDisputedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));
        await RefreshDirtyForecastAsync(tenantId, projectId);
        await disputed.HandleAsync(CreateDisputedEnvelope(tenantId, projectId, invoiceId, "price mismatch"));
        await RefreshDirtyForecastAsync(tenantId, projectId);
        Assert.Equal(0m, (await GetForecastAsync(tenantId, projectId))
            .Positions.Sum(p => p.ExpectedOutflows));

        await matched.HandleAsync(CreateMatchedEnvelope(
            tenantId, projectId, invoiceId, Guid.NewGuid(), newEventId: Guid.NewGuid()));
        var payable = await ReadPayableAsync(tenantId, invoiceId);
        Assert.Equal("matched", payable.Status);
        Assert.Null(payable.PreviousStatus);
        Assert.Equal(PostedDueDate, payable.DueDate);
        Assert.Equal("payable.restored", await ReadDirtyReasonAsync(tenantId, projectId));
        await RefreshDirtyForecastAsync(tenantId, projectId);

        var view = await GetForecastAsync(tenantId, projectId);
        Assert.Equal(1500.50m, view.Positions.Sum(p => p.ExpectedOutflows));
        Assert.Equal(3, view.InputVersion);
        Assert.Equal(5, view.ConsumedDirtyVersion);
    }

    [CashPostgresFact]
    public async Task MarkPaid_PersistedThroughRealPath_ExcludesPayableFromRefreshedForecast()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var posted = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        await posted.HandleAsync(CreatePostedEnvelope(tenantId, projectId, invoiceId, Guid.NewGuid()));
        await RefreshDirtyForecastAsync(tenantId, projectId);
        Assert.Equal(1500.50m, (await GetForecastAsync(tenantId, projectId))
            .Positions.Sum(p => p.ExpectedOutflows));

        await using (var db = CreateForecastDb(tenantId))
        {
            var payable = await db.Payables
                .FirstAsync(p => p.TenantId == tenantId && p.SourceId == invoiceId);
            payable.MarkPaid(DateOnly.FromDateTime(Clock.UtcNow.UtcDateTime), 1500.50m, Guid.NewGuid(), Clock);
            await new ForecastDirtyTracker(db).MarkDirtyAsync(
                tenantId, projectId, ForecastDirtyReasons.PayablePaid, Clock.UtcNow);
            await new PayableRepository(db).UpdateAsync(payable);
        }

        Assert.Equal("payable.paid", await ReadDirtyReasonAsync(tenantId, projectId));
        await RefreshDirtyForecastAsync(tenantId, projectId);

        var view = await GetForecastAsync(tenantId, projectId);
        Assert.Equal(0m, view.Positions.Sum(p => p.ExpectedOutflows));
        Assert.Equal(2, view.InputVersion);
        Assert.Equal(3, view.ConsumedDirtyVersion);
    }

    [CashPostgresFact]
    public async Task TenantB_CannotRead_TenantA_Payables_ThroughAppRole()
    {
        if (!fixture.Enabled) return;

        using var provider = BuildProvider();
        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoicePostedV1>>();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await handler.HandleAsync(CreatePostedEnvelope(tenantA, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal(1, await CountPayablesViaAppRoleAsync(tenantA));
        Assert.Equal(0, await CountPayablesViaAppRoleAsync(tenantB));
    }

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
        services.AddScoped<IReceivableRepository>(sp =>
            new ReceivableRepository(sp.GetRequiredService<CashDbContext>()));
        services.AddScoped<IForecastDirtyTracker, ForecastDirtyTracker>();
        services.AddSingleton<IProcessedEventStore>(new DbProcessedEventStore(async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AdminConnectionString);
            await conn.OpenAsync(ct);
            return conn;
        }));
        services.AddSingleton<IEventHandler<SupplierInvoicePostedV1>, SupplierInvoicePostedConsumer>();
        services.AddSingleton<IEventHandler<SupplierInvoiceMatchedV1>, SupplierInvoiceMatchedConsumer>();
        services.AddSingleton<IEventHandler<SupplierInvoiceDisputedV1>, SupplierInvoiceDisputedConsumer>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static EventEnvelope<SupplierInvoicePostedV1> CreatePostedEnvelope(
        Guid tenantId, Guid projectId, Guid invoiceId, Guid actorId,
        Guid? newEventId = null, DateOnly? dueDate = null) =>
        new(
            EventId: newEventId ?? Guid.CreateVersion7(),
            Type: SupplierInvoicePostedV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: actorId == Guid.Empty ? null : actorId,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new SupplierInvoicePostedV1(
                SupplierInvoiceId: invoiceId,
                InvoiceNumber: "INV-1",
                ProjectId: projectId,
                SupplierId: Guid.NewGuid(),
                PurchaseOrderId: Guid.NewGuid(),
                TotalAmount: 1500.50m,
                Currency: "SAR",
                InvoiceDate: PostedDueDate.AddDays(-30),
                DueDate: dueDate ?? PostedDueDate));

    private static EventEnvelope<SupplierInvoiceMatchedV1> CreateMatchedEnvelope(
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

    private static EventEnvelope<SupplierInvoiceDisputedV1> CreateDisputedEnvelope(
        Guid tenantId, Guid projectId, Guid invoiceId, string reason) =>
        new(
            EventId: Guid.CreateVersion7(),
            Type: SupplierInvoiceDisputedV1.EventTypeName,
            OccurredAt: Clock.UtcNow,
            TenantId: tenantId,
            ProjectId: projectId,
            ActorId: Guid.NewGuid(),
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new SupplierInvoiceDisputedV1(
                SupplierInvoiceId: invoiceId,
                InvoiceNumber: "INV-1",
                SupplierInvoiceNumber: "SUP-INV-1",
                ProjectId: projectId,
                SupplierId: Guid.NewGuid(),
                PurchaseOrderId: Guid.NewGuid(),
                TotalAmount: 1500.50m,
                Currency: "SAR",
                Reason: reason));

    private sealed record PayableRow(
        Guid CreatedBy, DateOnly DueDate, decimal AmountBase, string Status,
        string? PreviousStatus, string? DisputedReason, int Priority);

    private async Task<PayableRow> ReadPayableAsync(Guid tenantId, Guid invoiceId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT created_by, due_date, amount_base, status, previous_status, disputed_reason, priority
            FROM cash.payables WHERE tenant_id = @t AND source_id = @s;
            """;
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("s", invoiceId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new PayableRow(
            reader.GetGuid(0),
            reader.GetFieldValue<DateOnly>(1),
            reader.GetDecimal(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.GetInt32(6));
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
