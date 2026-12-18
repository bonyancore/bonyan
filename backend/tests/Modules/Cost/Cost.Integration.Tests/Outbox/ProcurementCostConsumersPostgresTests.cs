using System.Data.Common;
using Construction.Core.Infrastructure;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Outbox;

public sealed class ProcurementCostConsumersPostgresTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    [DockerFact]
    public async Task FullProcurementLifecycle_ProducesExactGoldenMeasureTotals_AndIsIdempotent()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;
        var wpId = refs.WorkPackageId;
        var ccId = refs.CostCodeId;
        var supplierId = Guid.CreateVersion7();
        var poId = Guid.CreateVersion7();
        var poLineId = Guid.CreateVersion7();
        var grnId = Guid.CreateVersion7();
        var invId = Guid.CreateVersion7();
        var payId = Guid.CreateVersion7();

        await using var provider = BuildProvider();

        // 1. PO Issued: 900,000 SAR committed
        var poIssued = new PurchaseOrderIssuedV1(
            poId, "PO-0001", 1, projectId, supplierId, DateTimeOffset.UtcNow, new DateOnly(2026, 5, 10),
            "NET30", 30, 900_000m, 900_000m, "SAR", 1m,
            [new PurchaseOrderIssuedLineV1(1, null, null, wpId, ccId, 100m, "M", 9000m, 0m, 900_000m, 900_000m, 9000m, 7, new DateOnly(2026, 5, 20))]);

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName, poIssued);
        // Duplicate delivery with new EventId (same PostingKey) must be a no-op
        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName, poIssued);

        // 2. GRN Posted: +540,000 accrued, -540,000 committed
        var grnPosted = new GoodsReceiptPostedV1(
            grnId, "GRN-0001", poId, projectId, supplierId, new DateOnly(2026, 5, 15), 540_000m,
            [new GoodsReceiptPostedLineV1(1, poLineId, 60m, 60m, 0m, "M", 9000m, 540_000m)]);

        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptPostedV1.EventTypeName, grnPosted);

        // 3. Supplier Invoice Matched: 450,000 invoiced (with 0 variance)
        var invMatched = new SupplierInvoiceMatchedV1(
            invId, "INV-0001", "SUP-INV-1", projectId, supplierId, poId, 450_000m, "SAR", "matched",
            [new SupplierInvoiceMatchedLineV1(poLineId, 50m, 50m, "matched", 0m, 450_000m)]);

        await DispatchAsync(provider, tenant.Value, projectId, SupplierInvoiceMatchedV1.EventTypeName, invMatched);

        // 4. Payment Executed: 300,000 paid ex VAT
        var payExecuted = new PaymentExecutedV1(
            payId, "PAY-0001", new DateOnly(2026, 5, 25), "BNK-1", 300_000m, "SAR",
            [new PaymentExecutedAllocationV1(invId, projectId, wpId, 300_000m, 1m, 300_000m)],
            Reversal: false);

        await DispatchAsync(provider, tenant.Value, projectId, PaymentExecutedV1.EventTypeName, payExecuted);

        var summary = await ReadSummaryAsync(provider, tenant, projectId);
        var committed = summary.ByMeasure.Single(m => m.Measure == "committed").AmountBase;
        var accrued = summary.ByMeasure.Single(m => m.Measure == "accrued").AmountBase;
        Assert.Equal(360_000m, committed);
        Assert.Equal(540_000m, accrued);
        Assert.Equal(450_000m, summary.ByMeasure.Single(m => m.Measure == "invoiced").AmountBase);
        Assert.Equal(300_000m, summary.ByMeasure.Single(m => m.Measure == "paid").AmountBase);
        Assert.Equal(900_000m, committed + accrued); // total exposure = open commitment + accrued
        Assert.Equal(240_000m, summary.AccruedNotPaid);
    }

    [DockerFact]
    public async Task InvoiceTrueUp_PoChangeAndCancel_AndReversals_UpdateMeasuresAccurately()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;
        var wpId = refs.WorkPackageId;
        var ccId = refs.CostCodeId;
        var supplierId = Guid.CreateVersion7();
        var poId = Guid.CreateVersion7();
        var poLineId = Guid.CreateVersion7();
        var grnId = Guid.CreateVersion7();
        var invId = Guid.CreateVersion7();
        var payId = Guid.CreateVersion7();

        await using var provider = BuildProvider();

        // PO Issued 200,000 -> Changed +50,000 -> GRN 180,000 -> Invoice 181,200 (+1,200 true-up)
        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName,
            new PurchaseOrderIssuedV1(poId, "PO-0002", 1, projectId, supplierId, DateTimeOffset.UtcNow, new DateOnly(2026, 6, 1),
                null, 0, 200_000m, 200_000m, "SAR", 1m,
                [new PurchaseOrderIssuedLineV1(1, null, null, wpId, ccId, 10m, "EA", 20_000m, 0m, 200_000m, 200_000m, 20_000m, 5, new DateOnly(2026, 6, 10))]));

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderChangedV1.EventTypeName,
            new PurchaseOrderChangedV1(poId, 2, 1, "amendment", "Scope increase", 50_000m,
                [new PurchaseOrderChangedLineV1(1, null, null, wpId, ccId, 12.5m, "EA", 20_000m, 0m, 250_000m, 250_000m, 50_000m, 20_000m, 5, new DateOnly(2026, 6, 10))]));

        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptPostedV1.EventTypeName,
            new GoodsReceiptPostedV1(grnId, "GRN-0002", poId, projectId, supplierId, new DateOnly(2026, 6, 5), 180_000m,
                [new GoodsReceiptPostedLineV1(1, poLineId, 9m, 9m, 0m, "EA", 20_000m, 180_000m)]));

        await DispatchAsync(provider, tenant.Value, projectId, SupplierInvoiceMatchedV1.EventTypeName,
            new SupplierInvoiceMatchedV1(invId, "INV-0002", "SUP-2", projectId, supplierId, poId, 181_200m, "SAR", "variance",
                [new SupplierInvoiceMatchedLineV1(poLineId, 9m, 9m, "variance", 1_200m, 180_000m)]));

        await DispatchAsync(provider, tenant.Value, projectId, PaymentExecutedV1.EventTypeName,
            new PaymentExecutedV1(payId, "PAY-0002", new DateOnly(2026, 6, 8), "BNK-2", 181_200m, "SAR",
                [new PaymentExecutedAllocationV1(invId, projectId, wpId, 181_200m, 1m, 181_200m)],
                Reversal: false));

        var mid = await ReadSummaryAsync(provider, tenant, projectId);
        Assert.Equal(70_000m, mid.ByMeasure.Single(m => m.Measure == "committed").AmountBase);
        Assert.Equal(181_200m, mid.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);
        Assert.Equal(181_200m, mid.ByMeasure.Single(m => m.Measure == "invoiced").AmountBase);
        Assert.Equal(181_200m, mid.ByMeasure.Single(m => m.Measure == "paid").AmountBase);

        // Reverse GRN and Payment, and Cancel remaining PO commitment
        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptReversedV1.EventTypeName,
            new GoodsReceiptReversedV1(grnId, "GRN-0002", poId, projectId, supplierId, "Damaged goods",
                [new GoodsReceiptReversedLineV1(poLineId, 9m, 180_000m)]));

        await DispatchAsync(provider, tenant.Value, projectId, PaymentExecutedV1.EventTypeName,
            new PaymentExecutedV1(payId, "PAY-0002", new DateOnly(2026, 6, 9), "BNK-2-REV", 181_200m, "SAR",
                [new PaymentExecutedAllocationV1(invId, projectId, wpId, 181_200m, 1m, 181_200m)],
                Reversal: true));

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderCancelledV1.EventTypeName,
            new PurchaseOrderCancelledV1(poId, 3, "Cancelled remainder", 70_000m,
                [new PurchaseOrderCancelledLineV1(1, wpId, ccId, 70_000m)]));

        var after = await ReadSummaryAsync(provider, tenant, projectId);
        Assert.Equal(180_000m, after.ByMeasure.Single(m => m.Measure == "committed").AmountBase);
        Assert.Equal(1_200m, after.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);
        Assert.Equal(0m, after.ByMeasure.Single(m => m.Measure == "paid").AmountBase);
    }

    [DockerFact]
    public async Task OutOfOrderPoChange_ThrowsForRetry_AndTenantIsolationHidesOtherTenantEntries()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        await SeedTenantRowAsync(tenantA.Value, "SAR");
        await SeedTenantRowAsync(tenantB.Value, "SAR");
        var refsA = await fixture.SeedCoreReferencesAsync(tenantA);
        var refsB = await fixture.SeedCoreReferencesAsync(tenantB);

        await using var provider = BuildProvider();

        // Out-of-order PurchaseOrderChangedV1 before PurchaseOrderIssuedV1 must throw so outbox retries
        var unknownPoId = Guid.CreateVersion7();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DispatchAsync(provider, tenantA.Value, refsA.ProjectId, PurchaseOrderChangedV1.EventTypeName,
                new PurchaseOrderChangedV1(unknownPoId, 2, 1, "amendment", "Too early", 10_000m,
                    [new PurchaseOrderChangedLineV1(1, null, null, refsA.WorkPackageId, refsA.CostCodeId, 1m, "EA", 10_000m, 0m, 10_000m, 10_000m, 10_000m, 10_000m, 1, new DateOnly(2026, 7, 1))])));

        // Post PO for tenant A and verify tenant B sees zero entries
        await DispatchAsync(provider, tenantA.Value, refsA.ProjectId, PurchaseOrderIssuedV1.EventTypeName,
            new PurchaseOrderIssuedV1(Guid.CreateVersion7(), "PO-ISO-1", 1, refsA.ProjectId, Guid.CreateVersion7(), DateTimeOffset.UtcNow, new DateOnly(2026, 7, 1),
                null, 0, 50_000m, 50_000m, "SAR", 1m,
                [new PurchaseOrderIssuedLineV1(1, null, null, refsA.WorkPackageId, refsA.CostCodeId, 5m, "EA", 10_000m, 0m, 50_000m, 50_000m, 10_000m, 1, new DateOnly(2026, 7, 5))]));

        var summaryB = await ReadSummaryAsync(provider, tenantB, refsB.ProjectId);
        Assert.Empty(summaryB.ByMeasure);
    }

    [DockerFact]
    public async Task ServiceInvoiceWithoutReceipt_PostsInvoiceAndAccrual_AndListsThemAsUnallocated()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;
        var supplierId = Guid.CreateVersion7();
        var poId = Guid.CreateVersion7();
        var poLineId = Guid.CreateVersion7();
        var invId = Guid.CreateVersion7();

        await using var provider = BuildProvider();

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName,
            new PurchaseOrderIssuedV1(poId, "PO-SVC", 1, projectId, supplierId, DateTimeOffset.UtcNow, new DateOnly(2026, 8, 1),
                null, 0, 100_000m, 100_000m, "SAR", 1m,
                [new PurchaseOrderIssuedLineV1(1, null, null, refs.WorkPackageId, refs.CostCodeId, 1m, "EA", 100_000m, 0m, 100_000m, 100_000m, 100_000m, 1, new DateOnly(2026, 8, 5))]));

        await DispatchAsync(provider, tenant.Value, projectId, SupplierInvoiceMatchedV1.EventTypeName,
            new SupplierInvoiceMatchedV1(invId, "INV-SVC", "SUP-SVC", projectId, supplierId, poId, 45_000m, "SAR", "matched",
                [new SupplierInvoiceMatchedLineV1(poLineId, 1m, 0m, "no_receipt", 45_000m, 0m)]));

        var summary = await ReadSummaryAsync(provider, tenant, projectId);
        Assert.Equal(45_000m, summary.ByMeasure.Single(m => m.Measure == "invoiced").AmountBase);
        Assert.Equal(45_000m, summary.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);

        var unallocated = await ReadUnallocatedAsync(provider, tenant, projectId);
        Assert.Contains(unallocated.Rows, row => row.Measure == "invoiced" && row.AmountBase == 45_000m);
        Assert.Contains(unallocated.Rows, row => row.Measure == "accrued" && row.AmountBase == 45_000m);
    }

    [DockerFact]
    public async Task ReversalBeforeOriginal_ThrowsForRetry_AndWritesNothing()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;
        var supplierId = Guid.CreateVersion7();

        await using var provider = BuildProvider();

        var grnId = Guid.CreateVersion7();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptReversedV1.EventTypeName,
                new GoodsReceiptReversedV1(grnId, "GRN-EARLY", Guid.CreateVersion7(), projectId, supplierId, "Early reversal",
                    [new GoodsReceiptReversedLineV1(Guid.CreateVersion7(), 1m, 100m)])));

        var paymentId = Guid.CreateVersion7();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DispatchAsync(provider, tenant.Value, projectId, PaymentExecutedV1.EventTypeName,
                new PaymentExecutedV1(paymentId, "PAY-EARLY", new DateOnly(2026, 8, 2), null, 100m, "SAR",
                    [new PaymentExecutedAllocationV1(Guid.CreateVersion7(), projectId, refs.WorkPackageId, 100m, 1m, 100m)],
                    Reversal: true)));

        var summary = await ReadSummaryAsync(provider, tenant, projectId);
        Assert.Empty(summary.ByMeasure);
    }

    [DockerFact]
    public async Task RedeliveredReversal_IsIdempotent_AndDoesNotDoubleReverse()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;
        var supplierId = Guid.CreateVersion7();
        var poId = Guid.CreateVersion7();
        var poLineId = Guid.CreateVersion7();
        var grnId = Guid.CreateVersion7();

        await using var provider = BuildProvider();

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName,
            new PurchaseOrderIssuedV1(poId, "PO-REV", 1, projectId, supplierId, DateTimeOffset.UtcNow, new DateOnly(2026, 9, 1),
                null, 0, 100_000m, 100_000m, "SAR", 1m,
                [new PurchaseOrderIssuedLineV1(1, null, null, refs.WorkPackageId, refs.CostCodeId, 4m, "EA", 25_000m, 0m, 100_000m, 100_000m, 25_000m, 1, new DateOnly(2026, 9, 5))]));

        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptPostedV1.EventTypeName,
            new GoodsReceiptPostedV1(grnId, "GRN-REV", poId, projectId, supplierId, new DateOnly(2026, 9, 3), 40_000m,
                [new GoodsReceiptPostedLineV1(1, poLineId, 2m, 2m, 0m, "EA", 20_000m, 40_000m)]));

        var reversal = new GoodsReceiptReversedV1(grnId, "GRN-REV", poId, projectId, supplierId, "Damaged",
            [new GoodsReceiptReversedLineV1(poLineId, 2m, 40_000m)]);

        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptReversedV1.EventTypeName, reversal);
        var first = await ReadSummaryAsync(provider, tenant, projectId);

        // Same reversal delivered again: no new rows, no error.
        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptReversedV1.EventTypeName, reversal);
        var second = await ReadSummaryAsync(provider, tenant, projectId);

        // The reversal restores both original rows: accrual returns to 0 and the consumed commitment
        // returns to the open commitment of the PO (100,000 - 40,000 + 40,000).
        Assert.Equal(100_000m, first.ByMeasure.Single(m => m.Measure == "committed").AmountBase);
        Assert.Equal(0m, first.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);
        Assert.Equal(
            first.ByMeasure.Single(m => m.Measure == "committed").AmountBase,
            second.ByMeasure.Single(m => m.Measure == "committed").AmountBase);
        Assert.Equal(0m, second.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);
    }

    [DockerFact]
    public async Task ForeignCurrencyPo_UsesDocumentRate_AndRoundsToFourDecimals()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;

        await using var provider = BuildProvider();

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName,
            new PurchaseOrderIssuedV1(Guid.CreateVersion7(), "PO-USD", 1, projectId, Guid.CreateVersion7(), DateTimeOffset.UtcNow,
                new DateOnly(2026, 10, 1), null, 0, 1_000.00005m, 3_750.00019m, "USD", 3.75m,
                [new PurchaseOrderIssuedLineV1(1, null, null, refs.WorkPackageId, refs.CostCodeId, 1m, "EA", 1_000.00005m, 0m, 1_000.00005m, 3_750.00019m, 1_000.00005m, 1, new DateOnly(2026, 10, 5))]));

        var entries = await ReadEntriesAsync(provider, tenant, projectId);
        var entry = Assert.Single(entries);
        Assert.Equal("USD", entry.Currency);
        Assert.Equal(3.75m, entry.FxRate);
        Assert.Equal(3_750.0002m, entry.AmountBase);
    }

    [DockerFact]
    public async Task ReturnNotePosted_ReducesAccruedAndRestoresCommitted_AndCancelReverses()
    {
        var tenant = TenantId.New();
        await SeedTenantRowAsync(tenant.Value, "SAR");
        var refs = await fixture.SeedCoreReferencesAsync(tenant);
        var projectId = refs.ProjectId;
        var supplierId = Guid.CreateVersion7();
        var poId = Guid.CreateVersion7();
        var poLineId = Guid.CreateVersion7();
        var grnId = Guid.CreateVersion7();
        var grnLineId = Guid.CreateVersion7();
        var returnNoteId = Guid.CreateVersion7();

        await using var provider = BuildProvider();

        await DispatchAsync(provider, tenant.Value, projectId, PurchaseOrderIssuedV1.EventTypeName,
            new PurchaseOrderIssuedV1(poId, "PO-RTN", 1, projectId, supplierId, DateTimeOffset.UtcNow, new DateOnly(2026, 12, 20),
                null, 0, 100_000m, 100_000m, "SAR", 1m,
                [new PurchaseOrderIssuedLineV1(1, null, null, refs.WorkPackageId, refs.CostCodeId, 4m, "EA", 25_000m, 0m, 100_000m, 100_000m, 25_000m, 1, new DateOnly(2026, 12, 22))]));

        await DispatchAsync(provider, tenant.Value, projectId, GoodsReceiptPostedV1.EventTypeName,
            new GoodsReceiptPostedV1(grnId, "GRN-RTN", poId, projectId, supplierId, new DateOnly(2026, 12, 18), 50_000m,
                [new GoodsReceiptPostedLineV1(1, poLineId, 2m, 2m, 0m, "EA", 25_000m, 50_000m)]));

        // Return 1 unit (25,000): accrued 50,000 -> 25,000 and committed 50,000 -> 75,000.
        var posted = new ReturnNotePostedV1(returnNoteId, "RTN-0001", grnId, poId, projectId, supplierId,
            new DateOnly(2026, 12, 19), "damaged", 25_000m, "SAR",
            [new ReturnNotePostedLineV1(1, grnLineId, poLineId, 1m, 25_000m, 25_000m)]);
        await DispatchAsync(provider, tenant.Value, projectId, ReturnNotePostedV1.EventTypeName, posted);
        // Redelivery with a new EventId must not double-post (same posting key).
        await DispatchAsync(provider, tenant.Value, projectId, ReturnNotePostedV1.EventTypeName, posted);

        var afterReturn = await ReadSummaryAsync(provider, tenant, projectId);
        Assert.Equal(75_000m, afterReturn.ByMeasure.Single(m => m.Measure == "committed").AmountBase);
        Assert.Equal(25_000m, afterReturn.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);

        // Cancelling the return reverses both return entries: back to 50,000 / 50,000.
        var cancelled = new ReturnNoteCancelledV1(returnNoteId, "RTN-0001", grnId, poId, projectId, supplierId,
            "entered by mistake", 25_000m, "SAR",
            [new ReturnNotePostedLineV1(1, grnLineId, poLineId, 1m, 25_000m, 25_000m)]);
        await DispatchAsync(provider, tenant.Value, projectId, ReturnNoteCancelledV1.EventTypeName, cancelled);
        await DispatchAsync(provider, tenant.Value, projectId, ReturnNoteCancelledV1.EventTypeName, cancelled);

        var afterCancel = await ReadSummaryAsync(provider, tenant, projectId);
        Assert.Equal(50_000m, afterCancel.ByMeasure.Single(m => m.Measure == "committed").AmountBase);
        Assert.Equal(50_000m, afterCancel.ByMeasure.Single(m => m.Measure == "accrued").AmountBase);
    }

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
        TEvent payload)
    {
        var envelope = new EventEnvelope<TEvent>(
            Guid.CreateVersion7(),
            eventType,
            DateTimeOffset.UtcNow,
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

    private static async Task<LedgerUnallocated> ReadUnallocatedAsync(ServiceProvider provider, TenantId tenant, Guid projectId)
    {
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        var reader = scope.ServiceProvider.GetRequiredService<ILedgerReader>();
        return await reader.UnallocatedAsync(projectId, null, CancellationToken.None);
    }

    private static async Task<IReadOnlyList<LedgerEntryDto>> ReadEntriesAsync(ServiceProvider provider, TenantId tenant, Guid projectId)
    {
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        var reader = scope.ServiceProvider.GetRequiredService<ILedgerReader>();
        var page = await reader.ListAsync(
            new LedgerQuery(projectId, null, null, null, null, null, null, 50, null),
            CancellationToken.None);
        return page.Items;
    }

    private static async Task<LedgerSummary> ReadSummaryAsync(ServiceProvider provider, TenantId tenant, Guid projectId)
    {
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        var reader = scope.ServiceProvider.GetRequiredService<ILedgerReader>();
        return await reader.SummaryAsync(projectId, null, CancellationToken.None);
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
        cmd.Parameters.AddWithValue("code", "cst203-" + tenantId.ToString("N")[^8..]);
        cmd.Parameters.AddWithValue("currency", baseCurrency);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;
        public bool IsAuthenticated => false;
    }
}
