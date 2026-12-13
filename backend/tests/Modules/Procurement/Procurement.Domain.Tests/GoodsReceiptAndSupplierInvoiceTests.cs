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
    public void PostingReceipt_UsesFivePercentOverDeliveryTolerance()
    {
        var (receipt, poLineId) = CreateReceipt(delivered: 10.5m, accepted: 10.5m, rejected: 0m);

        receipt.Post("GRN-0005", Guid.NewGuid(), Now, periodOpen: true, requireReceiptEvidence: true,
            mayAcceptOver: false, acceptOverReason: null,
            new Dictionary<Guid, GoodsReceiptPoLineSnapshot>
            {
                [poLineId] = new(poLineId, 1, 10m, "BAG", 100m, 0m,
                    Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.ReceiptOverDeliveryPct)
            }, new Dictionary<Guid, decimal>());

        Assert.Equal(GoodsReceiptToleranceDecision.Within, Assert.Single(receipt.Lines).ToleranceDecision);
    }

    [Fact]
    public void PostingReceipt_RejectsAcceptedQuantityAboveFivePercentToleranceWithoutOverride()
    {
        var (receipt, poLineId) = CreateReceipt(delivered: 10.51m, accepted: 10.51m, rejected: 0m);

        var error = Assert.Throws<DomainRuleViolation>(() => receipt.Post("GRN-0006", Guid.NewGuid(), Now,
            periodOpen: true, requireReceiptEvidence: true, mayAcceptOver: false, acceptOverReason: null,
            new Dictionary<Guid, GoodsReceiptPoLineSnapshot>
            {
                [poLineId] = new(poLineId, 1, 10m, "BAG", 100m, 0m,
                    Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.ReceiptOverDeliveryPct)
            }, new Dictionary<Guid, decimal>()));

        Assert.Equal("procurement.receipt_exceeds_tolerance", error.Code);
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
        Assert.Equal(Now, invoice.RegisteredAt);
        Assert.Contains(invoice.PendingIntegrationEvents, item => item.GetType().Name == "SupplierInvoiceRegisteredV1");
        Assert.Contains(invoice.PendingIntegrationEvents, item => item.GetType().Name == "SupplierInvoiceMatchedV1");
    }

    [Fact]
    public void InvoiceRematch_KeepsItsOriginalRegistrationTimeAndNumber()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);
        var firstMatch = new Dictionary<Guid, ThreeWayMatchResult>
        {
            [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        };

        invoice.Match("PRC-SI-0001", Guid.NewGuid(), firstMatch, actor, Now);
        invoice.DrainIntegrationEvents();
        invoice.Dispute("supplier price differs", actor, Now.AddMinutes(1));
        invoice.DrainIntegrationEvents();
        invoice.Match("PRC-SI-0001", Guid.NewGuid(), firstMatch, actor, Now.AddHours(1));

        Assert.Equal("PRC-SI-0001", invoice.InvoiceNumber);
        Assert.Equal(Now, invoice.RegisteredAt);
        Assert.DoesNotContain(invoice.PendingIntegrationEvents, item => item.GetType().Name == "SupplierInvoiceRegisteredV1");
    }

    [Fact]
    public void FirstInvoiceMatch_RequiresPlatformAllocatedNumber()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);

        var error = Assert.Throws<DomainRuleViolation>(() => invoice.Match(null, Guid.NewGuid(),
            new Dictionary<Guid, ThreeWayMatchResult>
            {
                [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
            }, actor, Now));

        Assert.Equal("procurement.invoice_number_required", error.Code);
        Assert.Equal(Now, invoice.RegisteredAt);
        Assert.Empty(invoice.PendingIntegrationEvents);
    }

    [Fact]
    public void InvoiceDraft_CalculatesAndChecksPrintedGrossWithinOneUnit()
    {
        var invoice = CreateInvoice(Guid.NewGuid());

        Assert.Equal(1140m, invoice.PrintedGrossAmount);
        Assert.Throws<DomainRuleViolation>(() => SupplierInvoice.CreateDraft(
            Guid.NewGuid(), TenantId.New(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "SUP-INV-002", Today, Today.AddDays(30), "EGP", 0m, null, Guid.NewGuid(), Now,
            [new SupplierInvoiceLineInput(Guid.NewGuid(), 1, "Cement", 10m, "BAG", 100m, 14m)],
            printedGrossAmount: 1200m));
    }

    [Fact]
    public void DefaultToleranceValues_MatchProcurementSpecification()
    {
        Assert.Equal(5m, Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.ReceiptOverDeliveryPct);
        Assert.Equal(5m, Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.ReceiptUnderDeliveryPct);
        Assert.Equal(1m, Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.InvoiceQuantityPct);
        Assert.Equal(2m, Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.InvoicePricePct);
        Assert.Equal(100m, Construction.Procurement.Core.Domain.ProcurementToleranceDefaults.InvoiceAmount);
    }

    [Fact]
    public void Matching_PriceBelowPoPriceAlwaysPassesAsWithinTolerance()
    {
        var match = ThreeWayMatcher.Match(new ThreeWayMatchInput(
            true, true, 10m, 10m, 10m, 0m, 10m, 100m, 50m,
            1m, 2m, 100m, 5m));

        Assert.Equal(InvoiceMatchLineResult.WithinTolerance, match.Result);
        Assert.Equal(-50m, match.PriceVariancePct);
        Assert.Equal(-500m, match.AmountVariance);
    }

    [Fact]
    public void Matching_QuantityWithinOnePercentIsWithinTolerance()
    {
        var match = ThreeWayMatcher.Match(new ThreeWayMatchInput(
            true, true, 100m, 100m, 100m, 0m, 101m, 10m, 10m,
            1m, 2m, 100m, 5m));

        Assert.Equal(InvoiceMatchLineResult.WithinTolerance, match.Result);
        Assert.Equal(100m, match.MatchableQty);
        Assert.Equal(1m, match.QtyVariance);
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
    public void InvoiceHold_RestoresItsPreviousMatchOutcome()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0003", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        }, actor, Now);

        invoice.PlaceOnHold("Need supplier clarification", actor, Now.AddMinutes(1));
        Assert.Equal(SupplierInvoiceStatus.OnHold, invoice.Status);
        Assert.Equal("Need supplier clarification", invoice.HoldReason);
        invoice.ReleaseHold(actor, Now.AddMinutes(2));

        Assert.Equal(SupplierInvoiceStatus.Matched, invoice.Status);
        Assert.Null(invoice.HoldReason);
    }

    [Fact]
    public void RejectingMatchedInvoice_QueuesReversalEventAndFreesItsNumber()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0004", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        }, actor, Now);
        invoice.DrainIntegrationEvents();
        invoice.Dispute("Incorrect invoice", actor, Now.AddMinutes(1));
        invoice.DrainIntegrationEvents();

        invoice.Reject("Supplier confirmed the error", actor, Now.AddMinutes(2));

        Assert.Equal(SupplierInvoiceStatus.Rejected, invoice.Status);
        var reversal = Assert.IsType<Construction.Procurement.Contracts.Events.SupplierInvoiceMatchedV1>(
            Assert.Single(invoice.PendingIntegrationEvents));
        Assert.True(reversal.Reversal);
        Assert.Equal("rejected", reversal.Status);
    }

    [Fact]
    public void CancellingInvoiceWithRecordedPaymentIsRejected()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var line = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0005", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        }, actor, Now);
        invoice.SubmitForApproval(Guid.NewGuid(), actor, Now.AddMinutes(1));
        invoice.ApplyApprovalOutcome(invoice.ApprovalInstanceId!.Value, true, Guid.NewGuid(), null, Now.AddMinutes(2));
        invoice.RecordPayment(10m, actor, Now.AddMinutes(3));

        var error = Assert.Throws<DomainRuleViolation>(() => invoice.Cancel("duplicate", actor, Now.AddMinutes(4)));

        Assert.Equal("procurement.invoice_already_paid", error.Code);
    }

    [Fact]
    public void InvoiceException_CanBeEditedThenRematchedWithoutChangingRegistrationNumber()
    {
        var actor = Guid.NewGuid();
        var invoice = CreateInvoice(actor);
        var originalLine = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0006", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [originalLine.Id] = new(InvoiceMatchLineResult.PriceVariance, 10m, 0m, 4m, 400m, 1000m)
        }, actor, Now);

        invoice.ReplaceForRematch(0m, "Corrected by supplier",
            [new SupplierInvoiceLineInput(originalLine.PurchaseOrderLineId, 1, "Cement", 10m, "BAG", 100m, 14m)],
            actor, Now.AddMinutes(1));

        Assert.Equal(SupplierInvoiceStatus.RequiresReview, invoice.Status);
        Assert.Equal("PRC_SI-0006", invoice.InvoiceNumber);
        Assert.Equal("Corrected by supplier", invoice.Comment);
        var correctedLine = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-0006", Guid.NewGuid(), new Dictionary<Guid, ThreeWayMatchResult>
        {
            [correctedLine.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
        }, actor, Now.AddMinutes(2));

        Assert.Equal(SupplierInvoiceStatus.Matched, invoice.Status);
        Assert.Equal("PRC_SI-0006", invoice.InvoiceNumber);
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
