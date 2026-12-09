using System.Text.Json;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>
/// The purchase-order aggregate is the real producer of the PRC-408 events. These tests run it on a
/// real PostgreSQL database and read the row it writes to <c>platform.outbox</c>, which is the input
/// the Cost consumers receive.
/// </summary>
public sealed class PurchaseOrderOutboxTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid ActorId = Guid.CreateVersion7();
    private static readonly Guid ApproverId = Guid.CreateVersion7();
    private static readonly Guid ProjectId = Guid.CreateVersion7();
    private static readonly Guid SupplierId = Guid.CreateVersion7();
    private static readonly Guid WorkPackageId = Guid.CreateVersion7();
    private static readonly Guid CostCodeId = Guid.CreateVersion7();
    private static readonly DateOnly OrderDate = new(2026, 12, 1);

    [PostgresFact]
    public async Task Issuing_a_purchase_order_writes_the_issued_event_to_the_outbox()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await SetTenantAsync(db, tenant);

        var order = NewOrder(tenant);
        db.PurchaseOrders.Add(order);
        Submit(order);
        order.ApplyApprovalOutcome(order.ApprovalInstanceId!.Value, approved: true, ApproverId, null, Now());
        order.Issue(ApproverId, supplierBlocked: false, periodOpen: true, Now());

        var outbox = new EfOutboxWriter(db, Tenant(tenant));
        Publish(order, outbox);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var rows = await ReadOutboxAsync(order.Id);
        var row = Assert.Single(rows);
        Assert.Equal(PurchaseOrderIssuedV1.EventTypeName, row.Type);
        Assert.Equal(tenant.Value, row.TenantId);
        Assert.Equal("purchase_order", row.AggregateType);

        using var payload = JsonDocument.Parse(row.Payload);
        var root = payload.RootElement;
        Assert.Equal("PO-0001", root.GetProperty("poNumber").GetString());
        Assert.Equal(1, root.GetProperty("versionNo").GetInt32());
        Assert.Equal(ProjectId, root.GetProperty("projectId").GetGuid());
        Assert.Equal(1200m, root.GetProperty("baseTotalAmount").GetDecimal());
        var line = Assert.Single(root.GetProperty("lines").EnumerateArray().ToArray());
        Assert.Equal(WorkPackageId, line.GetProperty("workPackageId").GetGuid());
        Assert.Equal(CostCodeId, line.GetProperty("costCodeId").GetGuid());
        Assert.Equal(1200m, line.GetProperty("baseLineAmount").GetDecimal());

        var stored = await db.PurchaseOrders.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == order.Id);
        Assert.Equal(PurchaseOrderStatus.Issued, stored.Status);
    }

    [PostgresFact]
    public async Task A_rolled_back_issue_leaves_no_order_and_no_event()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await SetTenantAsync(db, tenant);

        var order = NewOrder(tenant);
        db.PurchaseOrders.Add(order);
        Submit(order);
        order.ApplyApprovalOutcome(order.ApprovalInstanceId!.Value, approved: true, ApproverId, null, Now());
        order.Issue(ApproverId, supplierBlocked: false, periodOpen: true, Now());
        Publish(order, new EfOutboxWriter(db, Tenant(tenant)));
        await db.SaveChangesAsync();

        await transaction.RollbackAsync();

        Assert.Empty(await ReadOutboxAsync(order.Id));
        await using var check = Context(tenant);
        Assert.False(await check.PurchaseOrders.AsNoTracking().AnyAsync(candidate => candidate.Id == order.Id));
    }

    [PostgresFact]
    public async Task Replaying_the_approval_outcome_produces_no_second_event()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await SetTenantAsync(db, tenant);

        var order = NewOrder(tenant);
        db.PurchaseOrders.Add(order);
        Submit(order);
        var approvalId = order.ApprovalInstanceId!.Value;

        order.ApplyApprovalOutcome(approvalId, approved: true, ApproverId, null, Now());
        order.ApplyApprovalOutcome(approvalId, approved: true, ApproverId, null, Now());
        order.Issue(ApproverId, supplierBlocked: false, periodOpen: true, Now());

        var events = order.DrainIntegrationEvents();
        Assert.Single(events);
        Assert.IsType<PurchaseOrderIssuedV1>(events[0]);

        await transaction.RollbackAsync();
    }

    [PostgresFact]
    public async Task Cancelling_an_issued_order_publishes_the_release_event_with_the_issued_amount()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await SetTenantAsync(db, tenant);

        var order = NewOrder(tenant);
        db.PurchaseOrders.Add(order);
        Submit(order);
        order.ApplyApprovalOutcome(order.ApprovalInstanceId!.Value, approved: true, ApproverId, null, Now());
        order.Issue(ApproverId, supplierBlocked: false, periodOpen: true, Now());
        order.DrainIntegrationEvents();
        order.Cancel("supplier withdrew", hasReceipts: false, hasInvoices: false, ActorId, Now());

        var outbox = new EfOutboxWriter(db, Tenant(tenant));
        Publish(order, outbox);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var rows = await ReadOutboxAsync(order.Id);
        var cancelled = Assert.Single(rows, row => row.Type == PurchaseOrderCancelledV1.EventTypeName);
        using var payload = JsonDocument.Parse(cancelled.Payload);
        Assert.Equal(1200m, payload.RootElement.GetProperty("releasedBaseAmount").GetDecimal());
        Assert.Equal("supplier withdrew", payload.RootElement.GetProperty("reason").GetString());
    }

    private ProcurementDbContext Context(TenantId tenant)
    {
        var context = new SettableTenantContext();
        context.SetTenant(tenant);
        return new ProcurementDbContext(fixture.Options<ProcurementDbContext>(ProcurementDbContext.Schema), context);
    }

    private static TenantId NewTenant() => new(Guid.CreateVersion7());

    private static SettableTenantContext Tenant(TenantId tenant)
    {
        var context = new SettableTenantContext();
        context.SetTenant(tenant);
        return context;
    }

    private static DateTimeOffset Now() => new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private static async Task SetTenantAsync(ProcurementDbContext db, TenantId tenant)
    {
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('app.tenant_id', {tenant.Value.ToString()}, true)");
    }

    private static PurchaseOrder NewOrder(TenantId tenant)
    {
        var input = new PurchaseOrderVersionInput(
            OrderDate,
            "EGP",
            FxRate: 1m,
            HeaderDiscountAmount: 0m,
            TransportAmount: 0m,
            TransportVatRatePct: 0m,
            Lines:
            [
                new PurchaseOrderLineInput(
                    PurchaseRequestLineId: null,
                    QuoteLineId: null,
                    MaterialId: null,
                    Description: "Reinforcement steel",
                    Quantity: 10m,
                    UnitCode: "TON",
                    UnitPrice: 120m,
                    DiscountPct: 0m,
                    VatRatePct: 0m,
                    WorkPackageId: WorkPackageId,
                    CostCodeId: CostCodeId,
                    NeededByDate: OrderDate.AddDays(7),
                    Schedule: [new PurchaseOrderDeliverySlotInput(OrderDate.AddDays(7), 10m)])
            ]);

        return PurchaseOrder.Create(
            Guid.CreateVersion7(),
            tenant,
            "PO-0001",
            ProjectId,
            SupplierId,
            PurchaseOrderOrigin.Manual,
            sourcePurchaseRequestId: null,
            sourceRfqId: null,
            sourceQuoteId: null,
            input,
            ActorId,
            Now());
    }

    private static void Submit(PurchaseOrder order)
    {
        var approvalId = Guid.CreateVersion7();
        order.SubmitForApproval(approvalId, ActorId, ProcurementBudgetDecision.NotChecked, null, Now());
    }

    private static void Publish(PurchaseOrder order, EfOutboxWriter outbox)
    {
        foreach (var integrationEvent in order.DrainIntegrationEvents())
        {
            switch (integrationEvent)
            {
                case PurchaseOrderIssuedV1 issued:
                    outbox.Publish(issued, order.ProjectId, ActorId);
                    break;
                case PurchaseOrderChangedV1 changed:
                    outbox.Publish(changed, order.ProjectId, ActorId);
                    break;
                case PurchaseOrderCancelledV1 cancelled:
                    outbox.Publish(cancelled, order.ProjectId, ActorId);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unexpected purchase-order event '{integrationEvent.GetType().Name}'.");
            }
        }
    }

    private async Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(Guid aggregateId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT type, tenant_id, aggregate_type, payload::text
            FROM platform.outbox
            WHERE aggregate_id = @id
            ORDER BY occurred_at
            """;
        command.Parameters.AddWithValue("id", aggregateId);

        var rows = new List<OutboxRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new OutboxRow(reader.GetString(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3)));
        }

        return rows;
    }

    private sealed record OutboxRow(string Type, Guid TenantId, string AggregateType, string Payload);
}

/// <summary>Runs only when a real PostgreSQL server is available (INTEGRATION_TESTS_ENABLED=true).</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            Skip = "Set INTEGRATION_TESTS_ENABLED=true to run PostgreSQL integration tests.";
        }
    }
}
