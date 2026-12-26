using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class RfqTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Send_RequiresLinesAndSupplierInvitations()
    {
        var rfq = CreateRfq();

        var error = Assert.Throws<DomainRuleViolation>(() => rfq.Send(Guid.NewGuid(), Now));

        Assert.Equal("procurement.rfq_invalid", error.Code);
    }

    [Fact]
    public void SendAndClose_TrackNoResponseAndAllowManualQuoteCapture()
    {
        var supplierId = Guid.CreateVersion7();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);

        rfq.Close(rfq.DeadlineAt);
        var quote = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        rfq.AddQuote(quote, rfq.DeadlineAt.AddMinutes(1), mayCaptureLate: true);

        Assert.Equal(RfqStatus.Closed, rfq.Status);
        Assert.Equal(RfqInvitationStatus.Quoted, Assert.Single(rfq.Invitations).Status);
        Assert.True(quote.IsLate);
    }

    [Fact]
    public void AddQuote_RejectsSupplierNotInvitedAndDuplicateCurrentQuote()
    {
        var supplierId = Guid.NewGuid();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "phone");
        rfq.Send(Guid.NewGuid(), Now);
        var quote = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        rfq.AddQuote(quote, Now, mayCaptureLate: false);

        var duplicate = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        var error = Assert.Throws<DomainRuleViolation>(() => rfq.AddQuote(duplicate, Now, mayCaptureLate: false));

        Assert.Equal("procurement.quote_exists_use_revise", error.Code);
    }

    [Fact]
    public void AddQuoteRevision_RequiresMatchingLineageAndLateCapturePermission()
    {
        var supplierId = Guid.NewGuid();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);
        var original = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        rfq.AddQuote(original, Now, mayCaptureLate: false);

        var wrongLineage = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id,
            revisionNo: 2, supersedesId: Guid.NewGuid());
        var lineageError = Assert.Throws<DomainRuleViolation>(() => rfq.AddQuoteRevision(
            wrongLineage, original.Id, Now, mayCaptureLate: false));
        Assert.Equal("procurement.quote_revision_invalid", lineageError.Code);
        Assert.True(original.IsCurrent);

        var lateRevision = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id,
            revisionNo: 2, supersedesId: original.Id);
        var lateError = Assert.Throws<DomainRuleViolation>(() => rfq.AddQuoteRevision(
            lateRevision, original.Id, rfq.DeadlineAt.AddMinutes(1), mayCaptureLate: false));
        Assert.Equal("procurement.rfq_closed_late_capture_denied", lateError.Code);
        Assert.True(original.IsCurrent);

        rfq.AddQuoteRevision(lateRevision, original.Id, rfq.DeadlineAt.AddMinutes(1), mayCaptureLate: true);

        Assert.False(original.IsCurrent);
        Assert.True(lateRevision.IsCurrent);
        Assert.True(lateRevision.IsLate);
    }

    [Fact]
    public void Award_RequiresReasonWhenTheSelectedQuoteIsNotRankOne()
    {
        var supplierId = Guid.NewGuid();
        var otherSupplierId = Guid.NewGuid();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "email");
        rfq.AddInvitation(otherSupplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);
        rfq.Close(rfq.DeadlineAt);
        var quote = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        var otherQuote = CreateQuote(rfq.TenantId, rfq.Id, otherSupplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        rfq.AddQuote(quote, rfq.DeadlineAt, mayCaptureLate: false);
        rfq.AddQuote(otherQuote, rfq.DeadlineAt, mayCaptureLate: false);
        var comparison = QuoteComparisonCalculator.Compute(rfq, [quote, otherQuote],
            new Dictionary<Guid, SupplierComparisonFacts>
            {
                [supplierId] = new(false, null),
                [otherSupplierId] = new(false, null)
            }, 0m, null,
            DateOnly.FromDateTime(Now.UtcDateTime));
        rfq.FreezeComparison(comparison, rfq.DeadlineAt);
        var nonRankOne = comparison.Lines.Single(line => line.Rank == 2).QuoteId;

        var error = Assert.Throws<DomainRuleViolation>(() => rfq.Award(
            Guid.NewGuid(), nonRankOne, "selected for availability", null, rfq.DeadlineAt));

        Assert.Equal("procurement.award_override_reason_required", error.Code);
        Assert.Equal(RfqStatus.Closed, rfq.Status);
    }

    [Fact]
    public void FreezeComparison_PreventsQuoteChanges()
    {
        var supplierId = Guid.NewGuid();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);
        rfq.Close(rfq.DeadlineAt);
        var quote = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id);
        rfq.AddQuote(quote, rfq.DeadlineAt, mayCaptureLate: false);
        rfq.FreezeComparison(QuoteComparisonCalculator.Compute(rfq, [quote],
            new Dictionary<Guid, SupplierComparisonFacts> { [supplierId] = new(false, null) }, 0m, null,
            DateOnly.FromDateTime(Now.UtcDateTime)), rfq.DeadlineAt);

        var error = Assert.Throws<DomainRuleViolation>(() => rfq.AddQuote(
            CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id),
            rfq.DeadlineAt, mayCaptureLate: false));

        Assert.Equal("procurement.comparison_frozen", error.Code);
    }

    private static Rfq CreateRfq(bool withLine = false)
    {
        var lines = withLine
            ? new[] { new RfqLineInput(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Cement", 100m, "BAG") }
            : [];
        return Rfq.Create(Guid.NewGuid(), TenantId.New(), "RFQ-001", Guid.NewGuid(), "Cement request",
            Now.AddHours(3), DateOnly.FromDateTime(Now.UtcDateTime.AddDays(5)), null, Guid.NewGuid(), Now, lines);
    }

    private static Quote CreateQuote(
        TenantId tenantId,
        Guid rfqId,
        Guid supplierId,
        Guid quoteId,
        Guid rfqLineId,
        int revisionNo = 1,
        Guid? supersedesId = null,
        decimal quantity = 100m) => Quote.Capture(
        quoteId, tenantId, "Q-001", rfqId, supplierId, null, QuoteChannel.Email, "EGP", 1m,
        DateOnly.FromDateTime(Now.UtcDateTime), DateOnly.FromDateTime(Now.UtcDateTime.AddDays(5)),
        30, 0m, 0m, 0m, 0m, 0m, false, null, null,
        [new QuoteLineInput(rfqLineId, quantity, 100m, 0m, 14m, QuoteSpecMatch.Match, 2)],
        revisionNo, supersedesId);

    [Fact]
    public void AddQuote_WithQuantityAboveRfqLine_IsRejectedWithoutAddingQuote()
    {
        var supplierId = Guid.NewGuid();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);
        var quote = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), rfq.Lines[0].Id, quantity: 101m);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            rfq.AddQuote(quote, rfq.DeadlineAt, mayCaptureLate: false));

        Assert.Equal("procurement.quote_line_exceeds_rfq", error.Code);
        Assert.Empty(rfq.Quotes);
        Assert.Equal(RfqInvitationStatus.Invited, rfq.Invitations.Single().Status);
    }

    [Fact]
    public void AddQuote_WithUnknownRfqLine_IsRejected()
    {
        var supplierId = Guid.NewGuid();
        var rfq = CreateRfq(withLine: true);
        rfq.AddInvitation(supplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);
        var quote = CreateQuote(rfq.TenantId, rfq.Id, supplierId, Guid.NewGuid(), Guid.NewGuid());

        var error = Assert.Throws<DomainRuleViolation>(() =>
            rfq.AddQuote(quote, rfq.DeadlineAt, mayCaptureLate: false));

        Assert.Equal("procurement.quote_line_rfq_mismatch", error.Code);
        Assert.Empty(rfq.Quotes);
    }
}
