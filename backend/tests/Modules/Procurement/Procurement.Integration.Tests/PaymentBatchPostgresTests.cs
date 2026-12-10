using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Domain.Payments;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>
/// PRC-411 payment batches on a real PostgreSQL database. Each test stores a batch through the real
/// aggregate and then runs the real application service, so it observes the invoice balances, the
/// statuses and the <c>platform.outbox</c> rows the running API produces.
/// </summary>
public sealed class PaymentBatchPostgresTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid ActorId = Guid.CreateVersion7();
    private static readonly Guid ApproverId = Guid.CreateVersion7();
    private static readonly Guid ProjectId = Guid.CreateVersion7();
    private static readonly Guid SupplierId = Guid.CreateVersion7();
    private static readonly Guid WorkPackageId = Guid.CreateVersion7();
    private static readonly DateOnly Today = new(2026, 12, 9);

    [PostgresFact]
    public async Task Executing_one_payment_moves_the_invoice_balance_and_writes_the_executed_event()
    {
        var tenant = NewTenant();
        var invoiceId = Guid.CreateVersion7();
        var batchId = Guid.CreateVersion7();
        await using var db = Context(tenant);
        await SetTenantAsync(db, tenant);
        await SeedPostedInvoiceAsync(db, tenant, invoiceId);

        var paymentId = await SeedApprovedBatchAsync(db, tenant, batchId, invoiceId);
        var service = Service(db, tenant);

        var executed = await service.ExecuteAsync(
            ActorId, batchId, paymentId, new RecordPaymentExecutionRequest(Today, "TRX-1"));

        Assert.True(executed.IsSuccess, executed.IsFailure ? executed.Error.Message : null);
        var payment = Assert.Single(executed.Value.Payments);
        Assert.Equal("executed", payment.Status);
        Assert.Equal("bank_transfer", payment.Method);
        Assert.Equal(570m, payment.Allocations[0].CashAmount);
        Assert.Equal(500m, payment.Allocations[0].PaidExVatAmount);
        Assert.Equal(0.5m, payment.Allocations[0].SettledFraction);
        Assert.Equal(570m, await PaidAmountAsync(invoiceId));

        var row = Assert.Single(
            await ReadOutboxAsync(tenant), candidate => candidate.Type == PaymentExecutedV1.EventTypeName);
        using var payload = JsonDocument.Parse(row.Payload);
        var root = payload.RootElement;
        Assert.False(root.GetProperty("reversal").GetBoolean());
        Assert.Equal(570m, root.GetProperty("amount").GetDecimal());
        Assert.Equal("PAY-0001-01", root.GetProperty("paymentNumber").GetString());
        var allocation = Assert.Single(root.GetProperty("allocations").EnumerateArray().ToArray());
        Assert.Equal(invoiceId, allocation.GetProperty("invoiceId").GetGuid());
        Assert.Equal(WorkPackageId, allocation.GetProperty("workPackageId").GetGuid());
    }

    [PostgresFact]
    public async Task Recording_the_same_execution_twice_pays_the_invoice_once()
    {
        var tenant = NewTenant();
        var invoiceId = Guid.CreateVersion7();
        var batchId = Guid.CreateVersion7();
        await using var db = Context(tenant);
        await SetTenantAsync(db, tenant);
        await SeedPostedInvoiceAsync(db, tenant, invoiceId);

        var paymentId = await SeedApprovedBatchAsync(db, tenant, batchId, invoiceId);
        var service = Service(db, tenant);

        var first = await service.ExecuteAsync(
            ActorId, batchId, paymentId, new RecordPaymentExecutionRequest(Today, "TRX-1"));
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Message : null);

        var second = await service.ExecuteAsync(
            ActorId, batchId, paymentId, new RecordPaymentExecutionRequest(Today, "TRX-1"));
        Assert.True(second.IsFailure);
        Assert.Equal(570m, await PaidAmountAsync(invoiceId));
        Assert.Single(await ReadOutboxAsync(tenant), row => row.Type == PaymentExecutedV1.EventTypeName);
    }

    [PostgresFact]
    public async Task Reversing_an_executed_payment_restores_the_balance_and_publishes_the_reversal()
    {
        var tenant = NewTenant();
        var invoiceId = Guid.CreateVersion7();
        var batchId = Guid.CreateVersion7();
        await using var db = Context(tenant);
        await SetTenantAsync(db, tenant);
        await SeedPostedInvoiceAsync(db, tenant, invoiceId);

        var paymentId = await SeedApprovedBatchAsync(db, tenant, batchId, invoiceId);
        var service = Service(db, tenant);

        var executed = await service.ExecuteAsync(
            ActorId, batchId, paymentId, new RecordPaymentExecutionRequest(Today, "TRX-1"));
        Assert.True(executed.IsSuccess, executed.IsFailure ? executed.Error.Message : null);

        var reversed = await service.ReverseAsync(ActorId, batchId, paymentId, new ReversePaymentRequest("returned"));
        Assert.True(reversed.IsSuccess, reversed.IsFailure ? reversed.Error.Message : null);
        Assert.Equal("reversed", Assert.Single(reversed.Value.Payments).Status);
        Assert.Equal(0m, await PaidAmountAsync(invoiceId));

        var executedRows = (await ReadOutboxAsync(tenant))
            .Where(row => row.Type == PaymentExecutedV1.EventTypeName)
            .ToArray();
        Assert.Equal(2, executedRows.Length);
        using var payload = JsonDocument.Parse(executedRows[1].Payload);
        Assert.True(payload.RootElement.GetProperty("reversal").GetBoolean());
        Assert.Equal(-570m, payload.RootElement.GetProperty("amount").GetDecimal());
    }

    [PostgresFact]
    public async Task Releasing_the_batch_publishes_one_scheduled_event_per_payment()
    {
        var tenant = NewTenant();
        var invoiceId = Guid.CreateVersion7();
        var batchId = Guid.CreateVersion7();
        await using var db = Context(tenant);
        await SetTenantAsync(db, tenant);
        await SeedPostedInvoiceAsync(db, tenant, invoiceId);

        var paymentId = await SeedApprovedBatchAsync(db, tenant, batchId, invoiceId, release: false);
        var service = Service(db, tenant);

        var released = await service.ReleaseAsync(ActorId, batchId);
        Assert.True(released.IsSuccess, released.IsFailure ? released.Error.Message : null);
        Assert.Equal("released", released.Value.Status);

        var row = Assert.Single(
            await ReadOutboxAsync(tenant), candidate => candidate.Type == PaymentScheduledV1.EventTypeName);
        using var payload = JsonDocument.Parse(row.Payload);
        Assert.Equal(batchId, payload.RootElement.GetProperty("batchId").GetGuid());
        Assert.Equal(paymentId, payload.RootElement.GetProperty("paymentId").GetGuid());
        Assert.Equal(570m, payload.RootElement.GetProperty("amount").GetDecimal());
    }

    [PostgresFact]
    public async Task A_batch_cannot_be_released_before_the_approval_arrives()
    {
        var tenant = NewTenant();
        var invoiceId = Guid.CreateVersion7();
        var batchId = Guid.CreateVersion7();
        await using var db = Context(tenant);
        await SetTenantAsync(db, tenant);
        await SeedPostedInvoiceAsync(db, tenant, invoiceId);

        await SeedApprovedBatchAsync(db, tenant, batchId, invoiceId, approve: false, release: false);
        var service = Service(db, tenant);

        var released = await service.ReleaseAsync(ActorId, batchId);

        Assert.True(released.IsFailure);
        Assert.DoesNotContain(await ReadOutboxAsync(tenant), row => row.Type == PaymentScheduledV1.EventTypeName);
    }

    private static PaymentBatchService Service(ProcurementDbContext db, TenantId tenant) =>
        new(db, new UnusedPlatformGateway(), Tenant(tenant), new FixedClock(Now()));

    private ProcurementDbContext Context(TenantId tenant) =>
        new(fixture.Options<ProcurementDbContext>(ProcurementDbContext.Schema), Tenant(tenant));

    /// <summary>Stores a batch that reached <c>approved</c> through the aggregate's own workflow.</summary>
    private static async Task<Guid> SeedApprovedBatchAsync(
        ProcurementDbContext db,
        TenantId tenant,
        Guid batchId,
        Guid invoiceId,
        bool approve = true,
        bool release = true)
    {
        var clock = new FixedClock(Now());
        var batch = PaymentBatch.Create(batchId, tenant, "PAY-0001", ProjectId, "EGP", ActorId, clock.UtcNow);
        batch.AddPayment(
            new PaymentInput(
                SupplierId,
                ProjectId,
                Today.AddDays(3),
                PaymentMethod.BankTransfer,
                [new PaymentAllocationInput(invoiceId, 570m, 500m, 0.5m, WorkPackageId)]),
            ActorId,
            clock.UtcNow);

        var approvalId = Guid.CreateVersion7();
        batch.SubmitForApproval(approvalId, ActorId, clock.UtcNow);
        if (approve)
        {
            batch.ApplyApprovalOutcome(approvalId, approved: true, ApproverId, null, clock.UtcNow);
            if (release)
            {
                batch.Release(ActorId, clock.UtcNow);
            }
        }

        batch.DrainIntegrationEvents();
        db.PaymentBatches.Add(batch);
        await db.SaveChangesAsync();
        return batch.Payments.Single().Id;
    }

    private async Task<decimal> PaidAmountAsync(Guid invoiceId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT amount_paid FROM procurement.supplier_invoices WHERE id = @id";
        command.Parameters.AddWithValue("id", invoiceId);
        return (decimal)(await command.ExecuteScalarAsync() ?? 0m);
    }

    /// <summary>
    /// The invoice references an issued purchase order, as the real matching flow does, so the test
    /// uses the real order aggregate to produce that row instead of writing its columns by hand.
    /// </summary>
    private static async Task SeedPostedInvoiceAsync(
        ProcurementDbContext db,
        TenantId tenant,
        Guid invoiceId)
    {
        var order = NewIssuedOrder(tenant);
        db.PurchaseOrders.Add(order);
        order.DrainIntegrationEvents();
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO procurement.supplier_invoices
              (id, tenant_id, supplier_invoice_number, supplier_invoice_number_normalized, project_id,
               supplier_id, purchase_order_id, invoice_date, due_date, currency, subtotal_amount, tax_amount,
               deduction_amount, total_amount, amount_paid, status, created_at, updated_at)
            VALUES
              ({invoiceId}, {tenant.Value}, {"INV-1"}, {"INV-1"}, {ProjectId}, {SupplierId},
               {order.Id}, {Today}, {Today.AddDays(30)}, {"EGP"}, {1000m}, {140m}, {0m}, {1140m},
               {0m}, {"posted"}, {DateTime.UtcNow}, {DateTime.UtcNow})
            """);
    }

    private static PurchaseOrder NewIssuedOrder(TenantId tenant)
    {
        var input = new PurchaseOrderVersionInput(
            Today,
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
                    CostCodeId: Guid.CreateVersion7(),
                    NeededByDate: Today.AddDays(7),
                    Schedule: [new PurchaseOrderDeliverySlotInput(Today.AddDays(7), 10m)])
            ]);

        var order = PurchaseOrder.Create(
            Guid.CreateVersion7(),
            tenant,
            "PO-" + Guid.NewGuid().ToString("N")[..8],
            ProjectId,
            SupplierId,
            PurchaseOrderOrigin.Manual,
            sourcePurchaseRequestId: null,
            sourceRfqId: null,
            sourceQuoteId: null,
            input,
            ActorId,
            Now());

        var approvalId = Guid.CreateVersion7();
        order.SubmitForApproval(approvalId, ActorId, ProcurementBudgetDecision.NotChecked, null, Now());
        order.ApplyApprovalOutcome(approvalId, approved: true, ApproverId, null, Now());
        order.Issue(ApproverId, supplierBlocked: false, periodOpen: true, Now());
        return order;
    }

    private static SettableTenantContext Tenant(TenantId tenant)
    {
        var context = new SettableTenantContext();
        context.SetTenant(tenant);
        return context;
    }

    private static TenantId NewTenant() => new(Guid.CreateVersion7());

    private static DateTimeOffset Now() => new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private static async Task SetTenantAsync(ProcurementDbContext db, TenantId tenant) =>
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('app.tenant_id', {tenant.Value.ToString()}, true)");

    private async Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(TenantId tenant)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT type, tenant_id, aggregate_type, payload::text
            FROM platform.outbox
            WHERE tenant_id = @tenant AND type LIKE 'procurement.payment.%'
            ORDER BY occurred_at, type
            """;
        command.Parameters.AddWithValue("tenant", tenant.Value);

        var rows = new List<OutboxRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new OutboxRow(reader.GetString(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3)));
        }

        return rows;
    }

    private sealed record OutboxRow(string Type, Guid TenantId, string AggregateType, string Payload);

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>Release, execute and reverse must not call the Platform gateway.</summary>
    private sealed class UnusedPlatformGateway : IProcurementPlatformGateway
    {
        public Task<string> AllocatePurchaseRequestNumberAsync(
            System.Data.Common.DbConnection connection,
            System.Data.Common.DbTransaction transaction,
            Guid recordId,
            CancellationToken cancellationToken = default) => throw NotUsed();

        public Task<Result<Guid>> RequestPurchaseApprovalAsync(
            System.Data.Common.DbConnection connection,
            System.Data.Common.DbTransaction transaction,
            Guid actorId,
            Guid requestId,
            Guid projectId,
            decimal amount,
            string currency,
            CancellationToken cancellationToken = default) => throw NotUsed();

        public Task<string> AllocateDocumentNumberAsync(
            System.Data.Common.DbConnection connection,
            System.Data.Common.DbTransaction transaction,
            string seriesCode,
            string recordType,
            Guid recordId,
            CancellationToken cancellationToken = default) => throw NotUsed();

        public Task<Result<Guid>> RequestDocumentApprovalAsync(
            System.Data.Common.DbConnection connection,
            System.Data.Common.DbTransaction transaction,
            string recordType,
            Guid actorId,
            Guid recordId,
            Guid projectId,
            decimal amount,
            string currency,
            CancellationToken cancellationToken = default) => throw NotUsed();

        private static InvalidOperationException NotUsed() =>
            new("This payment-batch path must not call the Platform gateway.");
    }
}
