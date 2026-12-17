using System.Data.Common;
using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>
/// CST-203: a goods receipt or a supplier invoice and its integration event must commit together.
/// These tests run the real application services on a real PostgreSQL database, so the evidence is
/// the rows in <c>procurement</c> and <c>platform.outbox</c> after each call, including the failure
/// paths that a unit test with an in-memory outbox cannot show.
/// </summary>
public sealed class SupplierDocumentOutboxAtomicityTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid ActorId = Guid.CreateVersion7();
    private static readonly Guid ApproverId = Guid.CreateVersion7();
    private static readonly Guid ProjectId = Guid.CreateVersion7();
    private static readonly Guid SupplierId = Guid.CreateVersion7();
    private static readonly Guid WorkPackageId = Guid.CreateVersion7();
    private static readonly DateOnly Today = new(2026, 12, 9);

    [PostgresFact]
    public async Task Posting_a_goods_receipt_writes_the_receipt_and_its_event()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var lineId = await SeedIssuedOrderAsync(db, tenant);

        var receiptId = await CreateReceiptAsync(db, tenant, lineId, "DN-1");
        var posted = await Service(db, tenant).PostAsync(receiptId, ActorId, mayAcceptOver: true, null);

        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Message : null);
        Assert.Equal("posted", posted.Value.Status);
        Assert.Equal("GRN-0001", posted.Value.GrnNumber);

        var row = Assert.Single(await ReadOutboxAsync(tenant), candidate =>
            candidate.Type == GoodsReceiptPostedV1.EventTypeName);
        Assert.Equal(receiptId, row.Payload.GetProperty("goodsReceiptId").GetGuid());
        Assert.Equal(1200m, row.Payload.GetProperty("acceptedAmount").GetDecimal());
        Assert.Equal("GRN-0001", row.Payload.GetProperty("grnNumber").GetString());
        // The envelope has no aggregate id of its own, so the outbox writer falls back to the project:
        // every receipt of one project is therefore delivered in order.
        Assert.Equal(ProjectId, row.AggregateId);
    }

    [PostgresFact]
    public async Task A_failed_goods_receipt_save_leaves_no_orphan_event()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var lineId = await SeedIssuedOrderAsync(db, tenant);
        var receiptId = await CreateReceiptAsync(db, tenant, lineId, "DN-1");

        // The document store refuses the update: the same SaveChanges also carries the event, so the
        // event must not survive on its own.
        await DropTriggerAsync(db, "reject_receipt_trigger", "procurement.goods_receipts");
        await ExecuteAsync(db,
            "CREATE OR REPLACE FUNCTION procurement.reject_receipt() RETURNS trigger AS " +
            "'BEGIN RAISE EXCEPTION ''document store unavailable''; END;' LANGUAGE plpgsql; " +
            "CREATE TRIGGER reject_receipt_trigger BEFORE UPDATE ON procurement.goods_receipts " +
            "FOR EACH ROW WHEN (NEW.id = '" + receiptId + "'::uuid) EXECUTE FUNCTION procurement.reject_receipt();");

        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await Service(db, tenant).PostAsync(receiptId, ActorId, mayAcceptOver: true, null));

        Assert.Empty(await ReadOutboxAsync(tenant));
        Assert.Equal("draft", await ReceiptStatusAsync(receiptId));
    }

    [PostgresFact]
    public async Task A_failed_outbox_insert_rolls_back_the_goods_receipt()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var lineId = await SeedIssuedOrderAsync(db, tenant);
        var receiptId = await CreateReceiptAsync(db, tenant, lineId, "DN-1");

        await RejectOutboxAsync(db, tenant);

        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await Service(db, tenant).PostAsync(receiptId, ActorId, mayAcceptOver: true, null));

        // Neither half of the transaction is visible: no event, and the receipt is still a draft
        // without a number, so nobody downstream can see a receipt that has no event.
        Assert.Empty(await ReadOutboxAsync(tenant));
        Assert.Equal("draft", await ReceiptStatusAsync(receiptId));
        Assert.Null(await ReceiptNumberAsync(receiptId));
        await DropTriggerAsync(db, "reject_outbox_trigger", "platform.outbox");
    }

    [PostgresFact]
    public async Task Posting_the_same_receipt_twice_writes_one_event()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var lineId = await SeedIssuedOrderAsync(db, tenant);
        var receiptId = await CreateReceiptAsync(db, tenant, lineId, "DN-1");

        var service = Service(db, tenant);
        var first = await service.PostAsync(receiptId, ActorId, mayAcceptOver: true, null);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Message : null);

        var second = await service.PostAsync(receiptId, ActorId, mayAcceptOver: true, null);

        Assert.True(second.IsFailure);
        Assert.Single(await ReadOutboxAsync(tenant), candidate =>
            candidate.Type == GoodsReceiptPostedV1.EventTypeName);
    }

    [PostgresFact]
    public async Task Two_concurrent_posts_of_one_receipt_write_one_event()
    {
        var tenant = NewTenant();
        Guid receiptId;
        await using (var seed = Context(tenant))
        {
            var lineId = await SeedIssuedOrderAsync(seed, tenant);
            receiptId = await CreateReceiptAsync(seed, tenant, lineId, "DN-1");
        }

        await using var left = Context(tenant);
        await using var right = Context(tenant);
        var leftService = Service(left, tenant);
        var rightService = Service(right, tenant);

        var attempts = await Task.WhenAll(
            Attempt(leftService),
            Attempt(rightService));

        Assert.Single(await ReadOutboxAsync(tenant), candidate =>
            candidate.Type == GoodsReceiptPostedV1.EventTypeName);
        Assert.Equal("posted", await ReceiptStatusAsync(receiptId));

        Task<bool> Attempt(GoodsReceiptService service) => Task.Run(async () =>
        {
            try
            {
                var result = await service.PostAsync(receiptId, ActorId, mayAcceptOver: true, null);
                return result.IsSuccess;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A loser of the row lock can surface as a concurrency failure; that is acceptable as
                // long as the receipt and its single event stay consistent.
                return false;
            }
        });
    }

    [PostgresFact]
    public async Task Posting_an_invoice_writes_the_invoice_and_its_event()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var invoiceId = Guid.CreateVersion7();
        await SeedApprovedInvoiceAsync(db, tenant, invoiceId);

        var posted = await InvoiceService(db, tenant).PostAsync(invoiceId, ActorId);

        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Message : null);
        Assert.Equal("posted", posted.Value.Status);

        var row = Assert.Single(await ReadOutboxAsync(tenant), candidate =>
            candidate.Type == SupplierInvoicePostedV1.EventTypeName);
        Assert.Equal(invoiceId, row.Payload.GetProperty("supplierInvoiceId").GetGuid());
        Assert.Equal(1140m, row.Payload.GetProperty("totalAmount").GetDecimal());
    }

    [PostgresFact]
    public async Task A_failed_outbox_insert_rolls_back_the_invoice_posting()
    {
        var tenant = NewTenant();
        await using var db = Context(tenant);
        var invoiceId = Guid.CreateVersion7();
        await SeedApprovedInvoiceAsync(db, tenant, invoiceId);

        await RejectOutboxAsync(db, tenant);

        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await InvoiceService(db, tenant).PostAsync(invoiceId, ActorId));

        Assert.Empty(await ReadOutboxAsync(tenant));
        Assert.Equal("approved", await InvoiceStatusAsync(invoiceId));
        await DropTriggerAsync(db, "reject_outbox_trigger", "platform.outbox");
    }

    private static GoodsReceiptService Service(ProcurementDbContext db, TenantId tenant) =>
        new(db, Tenant(tenant), new FixedClock(Now()),
            new OpenPeriodGuard(), new UsableFileEvidence(), new FixedDocumentGateway(), null);

    private static SupplierInvoiceService InvoiceService(ProcurementDbContext db, TenantId tenant) =>
        new(db, Tenant(tenant), new FixedClock(Now()), new FixedDocumentGateway(), new OpenPeriodGuard());

    private ProcurementDbContext Context(TenantId tenant) =>
        new(fixture.Options<ProcurementDbContext>(ProcurementDbContext.Schema), Tenant(tenant));

    private static async Task RejectOutboxAsync(ProcurementDbContext db, TenantId tenant)
    {
        await DropTriggerAsync(db, "reject_outbox_trigger", "platform.outbox");
        await ExecuteAsync(db,
            "CREATE OR REPLACE FUNCTION platform.reject_outbox() RETURNS trigger AS " +
            "'BEGIN RAISE EXCEPTION ''outbox unavailable''; END;' LANGUAGE plpgsql; " +
            "CREATE TRIGGER reject_outbox_trigger BEFORE INSERT ON platform.outbox " +
            "FOR EACH ROW WHEN (NEW.tenant_id = '" + tenant.Value + "'::uuid) EXECUTE FUNCTION platform.reject_outbox();");
    }

    private static async Task DropTriggerAsync(ProcurementDbContext db, string trigger, string table) =>
        await ExecuteAsync(db, "DROP TRIGGER IF EXISTS " + trigger + " ON " + table + ";");

    /// <summary>Runs DDL through ADO.NET: a trigger body cannot take SQL parameters.</summary>
    private static async Task ExecuteAsync(ProcurementDbContext db, string sql)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> CreateReceiptAsync(
        ProcurementDbContext db, TenantId tenant, Guid lineId, string deliveryNoteNo)
    {
        var request = new CreateGoodsReceiptRequest(
            ProjectId, await OrderIdAsync(db), Guid.CreateVersion7(), Today, ActorId, null, null,
            deliveryNoteNo, null, null,
            [new CreateGoodsReceiptLine(lineId, 1, 10m, 10m, 0m, "TON", "good")],
            [new GoodsReceiptAttachmentRequest(Guid.CreateVersion7(), null, GoodsReceiptAttachmentKind.DeliveryNote)]);

        var created = await Service(db, tenant).CreateAsync(ActorId, request);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);
        return created.Value.Id;
    }

    private static async Task<Guid> OrderIdAsync(ProcurementDbContext db) =>
        await db.PurchaseOrders.Select(order => order.Id).SingleAsync();

    private async Task<string> ReceiptStatusAsync(Guid receiptId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT status FROM procurement.goods_receipts WHERE id = @id";
        command.Parameters.AddWithValue("id", receiptId);
        return (string)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Receipt missing."));
    }

    private async Task<string?> ReceiptNumberAsync(Guid receiptId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT grn_number FROM procurement.goods_receipts WHERE id = @id";
        command.Parameters.AddWithValue("id", receiptId);
        return await command.ExecuteScalarAsync() as string;
    }

    private async Task<string> InvoiceStatusAsync(Guid invoiceId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT status FROM procurement.supplier_invoices WHERE id = @id";
        command.Parameters.AddWithValue("id", invoiceId);
        return (string)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Invoice missing."));
    }

    /// <summary>Stores an issued order and returns the id of its first line.</summary>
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

    /// <summary>Stores an approved invoice the way the matching and approval flow leaves it.</summary>
    private static async Task SeedApprovedInvoiceAsync(ProcurementDbContext db, TenantId tenant, Guid invoiceId)
    {
        var lineId = await SeedIssuedOrderAsync(db, tenant);
        var orderId = await db.PurchaseOrders.Select(order => order.Id).SingleAsync();
        var versionId = await db.PurchaseOrderVersions.Select(version => version.Id).SingleAsync();

        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO procurement.supplier_invoices
               (id, tenant_id, invoice_number, supplier_invoice_number, supplier_invoice_number_normalized,
                project_id, supplier_id, purchase_order_id, purchase_order_version_id, invoice_date,
                due_date, currency, subtotal_amount, tax_amount, deduction_amount, total_amount,
                amount_paid, status, created_at, updated_at)
             VALUES
               ({invoiceId}, {tenant.Value}, {("SI-" + invoiceId.ToString("N")[..6])}, {"INV-1"},
                {"INV-1"}, {ProjectId}, {SupplierId}, {orderId}, {versionId}, {Today},
                {Today.AddDays(30)}, {"EGP"}, {1000m}, {140m}, {0m}, {1140m},
                {0m}, {"approved"}, {DateTime.UtcNow}, {DateTime.UtcNow})
             """);

        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO procurement.supplier_invoice_lines
               (id, tenant_id, supplier_invoice_id, line_no, purchase_order_line_id, purchase_order_line_no,
                description, quantity, unit_code, conversion_factor, unit_price, tax_rate_pct,
                line_amount, tax_amount, match_result, matchable_quantity, quantity_variance,
                amount_variance, accrued_amount_matched)
             VALUES
               ({Guid.CreateVersion7()}, {tenant.Value}, {invoiceId}, {1}, {lineId}, {1},
                {"Reinforcement steel"}, {10m}, {"TON"}, {1m}, {100m}, {14m},
                {1000m}, {140m}, {"matched"}, {10m}, {0m},
                {0m}, {0m})
             """);
    }

    private async Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(TenantId tenant)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT type, aggregate_id, payload::text
            FROM platform.outbox
            WHERE tenant_id = @tenant AND type LIKE 'procurement.%'
            ORDER BY occurred_at, type
            """;
        command.Parameters.AddWithValue("tenant", tenant.Value);

        var rows = new List<OutboxRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new OutboxRow(reader.GetString(0), reader.GetGuid(1), reader.GetString(2)));
        }

        return rows;
    }

    private static SettableTenantContext Tenant(TenantId tenant)
    {
        var context = new SettableTenantContext();
        context.SetTenant(tenant);
        return context;
    }

    private static TenantId NewTenant() => new(Guid.CreateVersion7());

    private static DateTimeOffset Now() => new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private sealed record OutboxRow(string Type, Guid AggregateId, System.Text.Json.JsonElement Payload)
    {
        public OutboxRow(string type, Guid aggregateId, string payload)
            : this(type, aggregateId, System.Text.Json.JsonDocument.Parse(payload).RootElement)
        {
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>The period boundary is a port; this test only needs the gate to answer "open".</summary>
    private sealed class OpenPeriodGuard : ICostPeriodGuard
    {
        public Task<bool> IsOpenAsync(Guid projectId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<PostingPeriodResolution> ResolvePostingPeriodAsync(
            Guid projectId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Procurement posting only asks the period guard whether the month is open.");
    }

    /// <summary>Platform's file check, as it answers for a stored and scanned file.</summary>
    private sealed class UsableFileEvidence : IFileEvidenceGateway
    {
        public Task<FileEvidenceState?> GetStateAsync(
            DbConnection connection, DbTransaction transaction, Guid fileId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<FileEvidenceState?>(new FileEvidenceState(fileId, "available", "clean"));
    }

    /// <summary>Platform numbering, as the real gateway would answer inside the caller's transaction.</summary>
    private sealed class FixedDocumentGateway : IProcurementDocumentGateway
    {
        public Task<string> AllocateDocumentNumberAsync(
            DbConnection connection, DbTransaction transaction, string seriesCode, Guid recordId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(seriesCode == "PRC_GRN" ? "GRN-0001" : "SI-0001");

        public Task<Construction.Kernel.Result<Guid>> RequestApprovalAsync(
            DbConnection connection, DbTransaction transaction, Guid actorId, string recordType,
            Guid recordId, Guid projectId, decimal amount, string currency,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("This test posts an already approved document.");
    }
}
