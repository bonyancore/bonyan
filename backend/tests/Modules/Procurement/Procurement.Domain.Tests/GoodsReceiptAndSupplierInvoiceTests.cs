using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class GoodsReceiptAndSupplierInvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public void PartialReceipt_IsNotMarkedAsFinalShortDeliveryWithoutSupplierConfirmation()
    {
        var (receipt, poLineId) = CreateReceipt(delivered: 4m, accepted: 4m, rejected: 0m);

        receipt.Post("GRN-0001", Guid.NewGuid(), Now, periodOpen: true, requireReceiptEvidence: true,
            mayAcceptOver: false, acceptOverReason: null,
            new Dictionary<Guid, GoodsReceiptPoLineSnapshot>
            {
                [poLineId] = new(poLineId, 1, 10m, "BAG", 100m, 0m, 0m)
            }, new Dictionary<Guid, decimal>());

        Assert.Equal(GoodsReceiptToleranceDecision.Within, Assert.Single(receipt.Lines).ToleranceDecision);
        Assert.Equal(GoodsReceiptStatus.Posted, receipt.Status);
    }

    [Fact]
    public void PostingRejectedGoods_RequiresLineSpecificPhotoEvidence()
    {
        var (receipt, poLineId) = CreateReceipt(delivered: 5m, accepted: 4m, rejected: 1m,
            rejectionReason: "damaged", includeRejectedGoodsPhoto: false);

        var error = Assert.Throws<DomainRuleViolation>(() => receipt.Post("GRN-0002", Guid.NewGuid(), Now,
            periodOpen: true, requireReceiptEvidence: true, mayAcceptOver: false, acceptOverReason: null,
            new Dictionary<Guid, GoodsReceiptPoLineSnapshot>
            {
                [poLineId] = new(poLineId, 1, 10m, "BAG", 100m, 0m, 0m)
            }, new Dictionary<Guid, decimal>()));

        Assert.Equal("procurement.receipt_rejection_evidence_required", error.Code);
        Assert.Equal(GoodsReceiptStatus.Draft, receipt.Status);
    }

    [Fact]
    public void ReversingReceipt_IsBlockedWhenItWouldUndoInvoicedQuantity()
    {
        var (receipt, poLineId) = CreateReceipt(delivered: 5m, accepted: 5m, rejected: 0m);
        receipt.Post("GRN-0003", Guid.NewGuid(), Now, periodOpen: true, requireReceiptEvidence: true,
            mayAcceptOver: false, acceptOverReason: null,
            new Dictionary<Guid, GoodsReceiptPoLineSnapshot>
            {
                [poLineId] = new(poLineId, 1, 10m, "BAG", 100m, 0m, 0m)
            }, new Dictionary<Guid, decimal>());

        var error = Assert.Throws<DomainRuleViolation>(() => receipt.Reverse("supplier return", Guid.NewGuid(),
            Now.AddHours(1), periodOpen: true, new Dictionary<Guid, decimal> { [poLineId] = 5m },
            new Dictionary<Guid, decimal> { [poLineId] = 6m }));

        Assert.Equal("procurement.receipt_already_invoiced", error.Code);
        Assert.Equal(GoodsReceiptStatus.Posted, receipt.Status);
    }

    [Fact]
    public void InvoiceMatch_RecordsRegistrationAndMatchedEvents()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0001", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        }, actor, Now);

        Assert.Equal(SupplierInvoiceStatus.Matched, invoice.Status);
        Assert.Contains(invoice.PendingIntegrationEvents, item => item.GetType().Name == "SupplierInvoiceRegisteredV1");
        Assert.Contains(invoice.PendingIntegrationEvents, item => item.GetType().Name == "SupplierInvoiceMatchedV1");
    }

    [Fact]
    public void DisputingMatchedInvoice_QueuesDisputeEventWithReason()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0002", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        }, actor, Now);
        invoice.DrainIntegrationEvents();

        invoice.Dispute("supplier price differs", actor, Now.AddMinutes(1));

        Assert.Equal(SupplierInvoiceStatus.Disputed, invoice.Status);
        var dispute = Assert.Single(invoice.PendingIntegrationEvents);
        Assert.Equal("SupplierInvoiceDisputedV1", dispute.GetType().Name);
    }

    [Fact]
    public void InvoiceAmounts_AreCalculatedFromQuantityPriceTaxAndDeduction()
    {
        var invoice = CreateInvoice(Guid.NewGuid());

        Assert.Equal(1000m, invoice.SubtotalAmount);
        Assert.Equal(140m, invoice.TaxAmount);
        Assert.Equal(40m, invoice.DeductionAmount);
        Assert.Equal(1100m, invoice.TotalAmount);
    }

    private static (GoodsReceipt Receipt, Guid PoLineId) CreateReceipt(decimal delivered, decimal accepted,
        decimal rejected, string? rejectionReason = null, bool includeRejectedGoodsPhoto = true)
    {
        var tenant = TenantId.New();
        var receiptId = Guid.NewGuid();
        var poLineId = Guid.NewGuid();
        var attachments = new List<GoodsReceiptAttachmentInput>
        {
            new(Guid.NewGuid(), null, GoodsReceiptAttachmentKind.DeliveryNote)
        };
        if (rejected > 0 && includeRejectedGoodsPhoto)
            attachments.Add(new GoodsReceiptAttachmentInput(Guid.NewGuid(), 1, GoodsReceiptAttachmentKind.RejectedGoods));

        var receipt = GoodsReceipt.CreateDraft(receiptId, tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Today, "DN-1", null, Guid.NewGuid(), null, null, null,
            Guid.NewGuid(), Now,
            [new GoodsReceiptLineInput(poLineId, 1, delivered, accepted, rejected, "BAG", "good", rejectionReason)],
            attachments);
        return (receipt, poLineId);
    }

    private static SupplierInvoice CreateInvoice(Guid actor) => SupplierInvoice.CreateDraft(Guid.NewGuid(),
        TenantId.New(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SUP-INV-001",
        Today, Today.AddDays(30), "EGP", 40m, null, actor, Now,
        [new SupplierInvoiceLineInput(Guid.NewGuid(), 1, "Cement", 10m, "BAG", 100m, 14m)]);
}
