using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class Procurement409And410Tests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static SupplierInvoice CreateDraft(
        decimal withHoldingRatePct = 0m, decimal stampAmount = 0m,
        SupplierInvoiceType type = SupplierInvoiceType.Invoice, Guid? originalInvoiceId = null)
    {
        return SupplierInvoice.CreateDraft(Guid.NewGuid(), TenantId.New(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), "SI-001", DateOnly.FromDateTime(Now.UtcDateTime),
            DateOnly.FromDateTime(Now.UtcDateTime.AddDays(30)), "EGP", 0m, "test", Guid.NewGuid(), Now,
            [new SupplierInvoiceLineInput(Guid.NewGuid(), 1, "Cement", 10m, "BAG", 100m, 14m)],
            printedGrossAmount: null, documentType: type, originalInvoiceId: originalInvoiceId,
            withholdingRatePct: withHoldingRatePct, stampAmount: stampAmount, taxCode: "VAT-14");
    }

    private static void Match(SupplierInvoice invoice, InvoiceMatchLineResult result)
    {
        var line = invoice.Lines.Single();
        invoice.Match("INV-0001", Guid.NewGuid(),
            new Dictionary<Guid, ThreeWayMatchResult>
            {
                [line.Id] = new(result, 10m, 0m, result == InvoiceMatchLineResult.PriceVariance ? 10m : 0m,
                    result == InvoiceMatchLineResult.PriceVariance ? 100m : 0m, 1000m)
            },
            Guid.NewGuid(), Now.AddMinutes(1));
    }

    [Fact]
    public void Invoice_WithholdingAndStampAdjustNetTotal()
    {
        var invoice = CreateDraft(withHoldingRatePct: 5m, stampAmount: 20m);

        Assert.Equal(1000m, invoice.SubtotalAmount);
        Assert.Equal(140m, invoice.TaxAmount);
        Assert.Equal(50m, invoice.WithholdingAmount);
        Assert.Equal(20m, invoice.StampAmount);
        Assert.Equal(1160m, invoice.PrintedGrossAmount);
        Assert.Equal(1110m, invoice.TotalAmount);
        Assert.Equal("VAT-14", invoice.TaxCode);
    }

    [Fact]
    public void CreditAndDebitNotes_RequireOriginalInvoiceAndKeepDocumentType()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            CreateDraft(type: SupplierInvoiceType.CreditNote, originalInvoiceId: null));
        Assert.Equal("procurement.invoice_original_required", error.Code);

        var originalId = Guid.NewGuid();
        var credit = CreateDraft(type: SupplierInvoiceType.CreditNote, originalInvoiceId: originalId);
        var debit = CreateDraft(type: SupplierInvoiceType.DebitNote, originalInvoiceId: originalId);

        Assert.Equal(SupplierInvoiceType.CreditNote, credit.DocumentType);
        Assert.Equal(originalId, credit.OriginalInvoiceId);
        Assert.Equal(SupplierInvoiceType.DebitNote, debit.DocumentType);
        Assert.Equal(originalId, debit.OriginalInvoiceId);
    }

    [Fact]
    public void AcceptVariance_MovesRequiresReviewToMatchedAndNeedsANote()
    {
        var invoice = CreateDraft();
        Match(invoice, InvoiceMatchLineResult.PriceVariance);
        Assert.Equal(SupplierInvoiceStatus.RequiresReview, invoice.Status);

        var missingNote = Assert.Throws<DomainRuleViolation>(() =>
            invoice.AcceptVariance(" ", Guid.NewGuid(), Now.AddHours(1)));
        Assert.Equal("procurement.invoice_variance_note_required", missingNote.Code);

        var actor = Guid.NewGuid();
        invoice.AcceptVariance("supplier price increase approved", actor, Now.AddHours(1));
        Assert.Equal(SupplierInvoiceStatus.Matched, invoice.Status);
        Assert.Equal(actor, invoice.VarianceAcceptedBy);
        Assert.Equal("supplier price increase approved", invoice.VarianceAcceptanceNote);
        Assert.Equal(InvoiceMatchLineResult.Matched, invoice.Lines.Single().MatchResult);

        var again = Assert.Throws<DomainRuleViolation>(() =>
            invoice.AcceptVariance("again", actor, Now.AddHours(2)));
        Assert.Equal("procurement.invoice_variance_not_acceptable", again.Code);
    }

    [Fact]
    public void ResolveDispute_RestoresMatchedOrApprovedStatusWithResolutionNote()
    {
        var invoice = CreateDraft();
        Match(invoice, InvoiceMatchLineResult.Matched);
        Assert.Equal(SupplierInvoiceStatus.Matched, invoice.Status);

        var disputeActor = Guid.NewGuid();
        invoice.Dispute("quantity mismatch", disputeActor, Now.AddHours(1));
        Assert.Equal(SupplierInvoiceStatus.Disputed, invoice.Status);

        var missing = Assert.Throws<DomainRuleViolation>(() =>
            invoice.ResolveDispute("", Guid.NewGuid(), Now.AddHours(2)));
        Assert.Equal("procurement.invoice_dispute_resolution_required", missing.Code);

        var resolver = Guid.NewGuid();
        invoice.ResolveDispute("supplier accepted correction", resolver, Now.AddHours(2));
        Assert.Equal(SupplierInvoiceStatus.Matched, invoice.Status);
        Assert.Equal("supplier accepted correction", invoice.DisputeResolutionNote);
        Assert.Equal(resolver, invoice.DisputeResolvedBy);
        Assert.Null(invoice.DisputeReason);

        // An approved invoice returns to Approved after its dispute is resolved.
        var approvalId = Guid.NewGuid();
        var submitter = Guid.NewGuid();
        invoice.SubmitForApproval(approvalId, submitter, Now.AddHours(3));
        invoice.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddHours(4));
        Assert.Equal(SupplierInvoiceStatus.Approved, invoice.Status);
        invoice.Dispute("price question", disputeActor, Now.AddHours(5));
        invoice.ResolveDispute("resolved", resolver, Now.AddHours(6));
        Assert.Equal(SupplierInvoiceStatus.Approved, invoice.Status);
    }

    [Fact]
    public void ReturnNote_PostsWithinAcceptedQuantityAndRejectsOverReturn()
    {
        var receiptLineId = Guid.NewGuid();
        var poLineId = Guid.NewGuid();
        var note = ReturnNote.CreateDraft(Guid.NewGuid(), TenantId.New(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime), "damaged bags", "3 bags",
            Guid.NewGuid(), Now,
            [new ReturnNoteLineInput(receiptLineId, poLineId, 1, 8m, "BAG", 100m, "damaged")]);
        Assert.Equal(800m, note.TotalAmount);

        var accepted = new Dictionary<Guid, decimal> { [receiptLineId] = 10m };
        var alreadyReturned = new Dictionary<Guid, decimal> { [receiptLineId] = 2m };

        var tooMany = Assert.Throws<DomainRuleViolation>(() =>
            note.Post("RTN-0001", Guid.NewGuid(), Now.AddHours(1), accepted, new Dictionary<Guid, decimal> { [receiptLineId] = 3m }));
        Assert.Equal("procurement.return_note_quantity_exceeds_accepted", tooMany.Code);

        note.Post("RTN-0001", Guid.NewGuid(), Now.AddHours(1), accepted, alreadyReturned);
        Assert.Equal(ReturnNoteStatus.Posted, note.Status);
        Assert.Equal("RTN-0001", note.ReturnNumber);
        Assert.NotNull(note.PostedAt);

        var postedAgain = Assert.Throws<DomainRuleViolation>(() =>
            note.Post("RTN-0002", Guid.NewGuid(), Now.AddHours(2), accepted, alreadyReturned));
        Assert.Equal("procurement.return_note_not_draft", postedAgain.Code);
    }

    [Fact]
    public void ReturnNote_DraftCanBeEditedAndCancelledWithReason()
    {
        var receiptLineId = Guid.NewGuid();
        var poLineId = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var note = ReturnNote.CreateDraft(Guid.NewGuid(), TenantId.New(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime), "wrong material", null,
            actor, Now,
            [new ReturnNoteLineInput(receiptLineId, poLineId, 1, 2m, "BAG", 100m)]);

        note.ReplaceDraft(DateOnly.FromDateTime(Now.UtcDateTime), "wrong material", "updated",
            actor, Now.AddHours(1),
            [new ReturnNoteLineInput(receiptLineId, poLineId, 1, 4m, "BAG", 100m)]);
        Assert.Equal(400m, note.TotalAmount);
        Assert.Equal("updated", note.Comment);

        var missingReason = Assert.Throws<DomainRuleViolation>(() => note.Cancel(" ", actor, Now.AddHours(2)));
        Assert.Equal("procurement.return_note_cancel_reason_required", missingReason.Code);

        note.Cancel("returned by mistake", actor, Now.AddHours(2));
        Assert.Equal(ReturnNoteStatus.Cancelled, note.Status);
        Assert.Equal("returned by mistake", note.CancelReason);
    }
}
