using System.Collections.Concurrent;
using System.Data.Common;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>
/// CST-203, the fan-out half: a procurement event must travel the real path
/// <c>service → platform.outbox → OutboxDispatcher → CompositeOutboxConsumerRegistry → IEventHandler</c>.
/// The tests use the module registrations a deployment uses, so the handler count says what the running
/// system would actually do with these events, not what a mock says it could do.
/// </summary>
public sealed class ProcurementToCostDispatchTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid ActorId = Guid.CreateVersion7();
    private static readonly Guid ApproverId = Guid.CreateVersion7();
    private static readonly Guid ProjectId = Guid.CreateVersion7();
    private static readonly Guid SupplierId = Guid.CreateVersion7();
    private static readonly Guid WorkPackageId = Guid.CreateVersion7();
    private static readonly DateOnly Today = new(2026, 12, 9);

    [PostgresFact]
    public async Task The_dispatcher_delivers_a_posted_goods_receipt_to_a_subscriber()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var lineId = await SeedIssuedOrderAsync(db, tenant);
        var receiptId = await CreateAndPostReceiptAsync(db, tenant, lineId);

        var tenantSetter = new SettableTenantContext();
        var probe = new GoodsReceiptProbe { TenantContext = tenantSetter };
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(Configuration());
        services.AddProcurementInfrastructure(Configuration());
        services.AddCostInfrastructure(Configuration());
        services.AddSingleton(probe);
        services.AddSingleton<IEventHandler<GoodsReceiptPostedV1>>(provider =>
            provider.GetRequiredService<GoodsReceiptProbe>());
        await using var provider = services.BuildServiceProvider();

        var registry = new CompositeOutboxConsumerRegistry(provider);
        foreach (var registration in provider.GetServices<IOutboxEventTypeRegistration>())
        {
            registration.RegisterEventTypes(registry);
        }

        var clock = new FixedClock(Now());
        var dispatcher = new OutboxDispatcher(
            new PostgresOutboxRepository(
                _ => Task.FromResult<DbConnection>(new NpgsqlConnection(fixture.ConnectionString))),
            tenantSetter,
            (message, cancellationToken) => registry.DeliverAsync(message, cancellationToken),
            "cst-203-dispatch-test",
            clock);

        await MakeOutboxDueAsync(tenant);
        var processed = await dispatcher.ProcessBatchAsync(batchSize: 50);

        Assert.True(processed > 0, "the dispatcher claimed nothing, so the fan-out was not exercised.");
        var state = await OutboxStateAsync(receiptId);
        Assert.True(probe.Deliveries.Length > 0,
            $"attempts={state.Attempts} dispatched={state.DispatchedAt} dead={state.DeadAt} claimed={processed}");
        var delivery = Assert.Single(probe.Deliveries, candidate =>
            candidate.Payload.GoodsReceiptId == receiptId);
        Assert.Equal(GoodsReceiptPostedV1.EventTypeName, delivery.Type);
        Assert.Equal(tenant.Value, delivery.TenantSeenByHandler);
        Assert.Equal(1200m, delivery.Payload.AcceptedAmount);
        Assert.Equal("GRN-0001", delivery.Payload.GrnNumber);

        Assert.NotNull(await DispatchedAtAsync(receiptId));
        Assert.Single(await OutboxTypesAsync(tenant), type => type == GoodsReceiptPostedV1.EventTypeName);
    }

    /// <summary>
    /// The wiring invariant of CST-203: the payload types are declared for the shared dispatcher, and
    /// any consumer that appears for them belongs to Cost. On this branch no consumer exists yet —
    /// they are in the draft Cost PR #96 — so the test asserts the rule instead of the current absence.
    /// </summary>
    [PostgresFact]
    public void Procurement_cost_events_are_routed_to_the_cost_module_only()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(Configuration());
        services.AddProcurementInfrastructure(Configuration());
        services.AddCostInfrastructure(Configuration());

        using var provider = services.BuildServiceProvider();

        string[] consumers =
        [
            .. provider.GetServices<IEventHandler<GoodsReceiptPostedV1>>().Select(handler => handler.ModuleCode),
            .. provider.GetServices<IEventHandler<GoodsReceiptReversedV1>>().Select(handler => handler.ModuleCode),
            .. provider.GetServices<IEventHandler<SupplierInvoicePostedV1>>().Select(handler => handler.ModuleCode),
            .. provider.GetServices<IEventHandler<PaymentScheduledV1>>().Select(handler => handler.ModuleCode),
            .. provider.GetServices<IEventHandler<PaymentExecutedV1>>().Select(handler => handler.ModuleCode)
        ];

        Assert.All(consumers, moduleCode => Assert.StartsWith("cost", moduleCode, StringComparison.Ordinal));

        // The event payloads are declared for the shared dispatcher, so a missing ledger entry can only
        // come from a missing consumer or a missing mapping rule, never from an unknown event type.
        var registrar = new RecordingRegistrar();
        foreach (var registration in provider.GetServices<IOutboxEventTypeRegistration>())
        {
            registration.RegisterEventTypes(registrar);
        }

        Assert.Equal(typeof(GoodsReceiptPostedV1), registrar.Types[GoodsReceiptPostedV1.EventTypeName]);
        Assert.Equal(typeof(SupplierInvoicePostedV1), registrar.Types[SupplierInvoicePostedV1.EventTypeName]);
        Assert.Equal(typeof(PaymentExecutedV1), registrar.Types[PaymentExecutedV1.EventTypeName]);
    }

    private IConfiguration Configuration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.ConnectionString,
                ["ConnectionStrings:OutboxDispatcher"] = fixture.ConnectionString
            })
            .Build();

    private ProcurementDbContext Context(TenantId tenant) =>
        new(fixture.Options<ProcurementDbContext>(ProcurementDbContext.Schema), Tenant(tenant));

    private static GoodsReceiptService Service(ProcurementDbContext db, TenantId tenant) =>
        new(db, Tenant(tenant), new FixedClock(Now()), new OpenPeriodGuard(), new UsableFileEvidence(),
            new FixedDocumentGateway(), null);

    private static async Task<Guid> CreateAndPostReceiptAsync(
        ProcurementDbContext db, TenantId tenant, Guid lineId)
    {
        var orderId = await db.PurchaseOrders.Select(order => order.Id).SingleAsync();
        var created = await Service(db, tenant).CreateAsync(ActorId, new CreateGoodsReceiptRequest(
            ProjectId, orderId, Guid.CreateVersion7(), Today, ActorId, null, null,
            "DN-1", null, null,
            [new CreateGoodsReceiptLine(lineId, 1, 10m, 10m, 0m, "TON", "good")],
            [new GoodsReceiptAttachmentRequest(Guid.CreateVersion7(), null,
                GoodsReceiptAttachmentKind.DeliveryNote)]));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);

        var posted = await Service(db, tenant)
            .PostAsync(created.Value.Id, ActorId, mayAcceptOver: true, null);
        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Message : null);
        return created.Value.Id;
    }

    private async Task MakeOutboxDueAsync(TenantId tenant)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE platform.outbox SET next_attempt_at = now() - interval '1 minute' WHERE tenant_id = @tenant;";
        command.Parameters.AddWithValue("tenant", tenant.Value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<DateTimeOffset?> DispatchedAtAsync(Guid receiptId) =>
        (await OutboxStateAsync(receiptId)).DispatchedAt;

    private async Task<(int Attempts, DateTimeOffset? DispatchedAt, DateTimeOffset? DeadAt)> OutboxStateAsync(
        Guid receiptId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempts, dispatched_at, dead_at FROM platform.outbox
            WHERE type = @type AND payload->>'goodsReceiptId' = @id
            """;
        command.Parameters.AddWithValue("type", GoodsReceiptPostedV1.EventTypeName);
        command.Parameters.AddWithValue("id", receiptId.ToString());
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return (0, null, null);
        }

        return (reader.GetInt32(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1),
            reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2));
    }

    private async Task<IReadOnlyList<string>> OutboxTypesAsync(TenantId tenant)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT type FROM platform.outbox WHERE tenant_id = @tenant ORDER BY occurred_at;";
        command.Parameters.AddWithValue("tenant", tenant.Value);
        var types = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            types.Add(reader.GetString(0));
        }

        return types;
    }

    private static async Task<Guid> SeedIssuedOrderAsync(ProcurementDbContext db, TenantId tenant)
    {
        var input = new PurchaseOrderVersionInput(
            Today, "EGP", FxRate: 1m, HeaderDiscountAmount: 0m, TransportAmount: 0m,
            TransportVatRatePct: 0m,
            Lines:
            [
                new PurchaseOrderLineInput(
                    PurchaseRequestLineId: null, QuoteLineId: null, MaterialId: null,
                    Description: "Reinforcement steel", Quantity: 10m, UnitCode: "TON",
                    UnitPrice: 120m, DiscountPct: 0m, VatRatePct: 0m,
                    WorkPackageId: WorkPackageId, CostCodeId: Guid.CreateVersion7(),
                    NeededByDate: Today.AddDays(7),
                    Schedule: [new PurchaseOrderDeliverySlotInput(Today.AddDays(7), 10m)])
            ]);

        var order = PurchaseOrder.Create(
            Guid.CreateVersion7(), tenant, "PO-" + Guid.NewGuid().ToString("N")[..8], ProjectId,
            SupplierId, PurchaseOrderOrigin.Manual, sourcePurchaseRequestId: null, sourceRfqId: null,
            sourceQuoteId: null, input, ActorId, Now());

        var approvalId = Guid.CreateVersion7();
        order.SubmitForApproval(approvalId, ActorId, ProcurementBudgetDecision.NotChecked, null, Now());
        order.ApplyApprovalOutcome(approvalId, approved: true, ApproverId, null, Now());
        order.Issue(ApproverId, supplierBlocked: false, periodOpen: true, Now());
        order.DrainIntegrationEvents();

        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Versions.Single(version => version.VersionNo == order.CurrentVersionNo)
            .Lines.Single().Id;
    }

    private static SettableTenantContext Tenant(TenantId tenant)
    {
        var context = new SettableTenantContext();
        context.SetTenant(tenant);
        return context;
    }

    private static TenantId NewTenant() => new(Guid.CreateVersion7());

    private static DateTimeOffset Now() => new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    /// <summary>What a Cost consumer would be, if one existed: a handler over the published contract.</summary>
    private sealed class GoodsReceiptProbe : IEventHandler<GoodsReceiptPostedV1>
    {
        private readonly ConcurrentQueue<(Guid EventId, string Type, Guid TenantSeenByHandler,
            GoodsReceiptPostedV1 Payload)> _deliveries = new();

        public ITenantContext? TenantContext { get; init; }

        public string ModuleCode => "cost.test-probe";

        public (Guid EventId, string Type, Guid TenantSeenByHandler, GoodsReceiptPostedV1 Payload)[]
            Deliveries => _deliveries.ToArray();

        public Task HandleAsync(
            EventEnvelope<GoodsReceiptPostedV1> envelope, CancellationToken cancellationToken = default)
        {
            var tenant = TenantContext
                ?? throw new InvalidOperationException("The dispatcher ran the handler with no tenant scope.");
            _deliveries.Enqueue((envelope.EventId, envelope.Type, tenant.Current.Value, envelope.Payload));
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingRegistrar : IOutboxEventTypeRegistrar
    {
        public Dictionary<string, Type> Types { get; } = new(StringComparer.Ordinal);

        public void RegisterEventType(string eventType, Type payloadType) => Types[eventType] = payloadType;
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class OpenPeriodGuard : ICostPeriodGuard
    {
        public Task<bool> IsOpenAsync(
            Guid projectId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<PostingPeriodResolution> ResolvePostingPeriodAsync(
            Guid projectId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Procurement only asks whether the month is open.");
    }

    private sealed class UsableFileEvidence : IFileEvidenceGateway
    {
        public Task<FileEvidenceState?> GetStateAsync(
            DbConnection connection, DbTransaction transaction, Guid fileId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<FileEvidenceState?>(new FileEvidenceState(fileId, "available", "clean"));
    }

    private sealed class FixedDocumentGateway : IProcurementDocumentGateway
    {
        public Task<string> AllocateDocumentNumberAsync(
            DbConnection connection, DbTransaction transaction, string seriesCode, Guid recordId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(seriesCode == "PRC_GRN" ? "GRN-0001" : "SI-0001");

        public Task<Result<Guid>> RequestApprovalAsync(
            DbConnection connection, DbTransaction transaction, Guid actorId, string recordType,
            Guid recordId, Guid projectId, decimal amount, string currency,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("This test posts an already approved document.");
    }
}
