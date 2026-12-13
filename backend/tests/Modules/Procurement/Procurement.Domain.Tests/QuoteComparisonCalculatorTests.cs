using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class QuoteComparisonCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Compute_UsesLandedCostCreditValueAdvanceCostAndRanking()
    {
        var (rfq, lineId, firstSupplier, secondSupplier) = CreateRfq();
        var first = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-1", rfq.Id, firstSupplier, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 30, 10m, 500m, 100m, 0m, 0m,
            false, null, null, [new QuoteLineInput(lineId, 10m, 100m, 0m, 14m, QuoteSpecMatch.Match, 2)]);
        var second = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-2", rfq.Id, secondSupplier, null,
            QuoteChannel.Phone, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m,
            false, null, null, [new QuoteLineInput(lineId, 10m, 101m, 0m, 14m, QuoteSpecMatch.Match, 3)]);

        var result = QuoteComparisonCalculator.Compute(rfq, [first, second], new Dictionary<Guid, SupplierComparisonFacts>
        {
            [firstSupplier] = new(false, 70m),
            [secondSupplier] = new(false, 95m)
        }, 2m, new QuoteComparisonWeights(70m, 15m, 15m), Today);

        var firstResult = result.Lines.Single(line => line.QuoteId == first.Id);
        var secondResult = result.Lines.Single(line => line.QuoteId == second.Id);
        Assert.Equal(1600m, firstResult.LandedAmount);
        Assert.Equal(32m, firstResult.CreditValueAmount);
        Assert.Equal(0.2133m, firstResult.AdvanceCostAmount);
        Assert.Equal(1568.2133m, firstResult.EffectiveAmount);
        Assert.Equal(2, firstResult.Rank);
        Assert.Equal(1, secondResult.Rank);
        Assert.Equal("manual-1", result.FormulaVersion);
    }

    [Fact]
    public void Compute_UsesTheConfiguredCreditValueFormulaWithoutAnUnspecifiedCap()
    {
        var (rfq, lineId, supplierId, _) = CreateRfq();
        var quote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-CREDIT", rfq.Id, supplierId, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 60, 0m, 0m, 0m, 0m, 0m,
            false, null, null, [new QuoteLineInput(lineId, 10m, 10m, 0m, 0m, QuoteSpecMatch.Match, 1)]);

        var result = QuoteComparisonCalculator.Compute(rfq, [quote],
            new Dictionary<Guid, SupplierComparisonFacts> { [supplierId] = new(false, null) },
            100m, null, Today);

        var comparison = Assert.Single(result.Lines);
        Assert.Equal(100m, comparison.LandedAmount);
        Assert.Equal(200m, comparison.CreditValueAmount);
        Assert.Equal(-100m, comparison.EffectiveAmount);
    }

    [Fact]
    public void Compute_ExcludesQuotesWhenSupplierEligibilityFactsAreMissing()
    {
        var (rfq, lineId, supplierId, _) = CreateRfq();
        var quote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-1", rfq.Id, supplierId, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m,
            false, null, null, [new QuoteLineInput(lineId, 10m, 100m, 0m, 0m, QuoteSpecMatch.Match, 1)]);

        var result = QuoteComparisonCalculator.Compute(rfq, [quote],
            new Dictionary<Guid, SupplierComparisonFacts>(), 0m, null, Today);

        var comparison = Assert.Single(result.Lines);
        Assert.Equal(QuoteExclusionReason.NotEligible, comparison.ExclusionReason);
        Assert.Null(comparison.Rank);
    }

    [Theory]
    [InlineData(true, null, null, "supplier_blocked")]
    [InlineData(false, true, null, "expired")]
    [InlineData(false, false, "NoMatch", "spec_no_match")]
    [InlineData(false, false, "Partial", "partial_quantity")]
    public void Compute_ExcludesQuotesThatFailHardFilters(
        bool supplierBlocked,
        bool? expired,
        string? specMatch,
        string expectedReason)
    {
        var (rfq, lineId, supplierId, _) = CreateRfq();
        var validUntil = expired == true ? Today.AddDays(-1) : Today.AddDays(10);
        var quantity = specMatch == "Partial" ? 5m : 10m;
        var match = specMatch == "NoMatch" ? QuoteSpecMatch.NoMatch : QuoteSpecMatch.Match;
        var receivedOn = expired == true ? Today.AddDays(-5) : Today;
        var quote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-1", rfq.Id, supplierId, null,
            QuoteChannel.Email, "EGP", 1m, receivedOn, validUntil, 0, 0m, 0m, 0m, 0m, 0m, false, null, null,
            [new QuoteLineInput(lineId, quantity, 100m, 0m, 0m, match, 1)]);
        var facts = new Dictionary<Guid, SupplierComparisonFacts> { [supplierId] = new(supplierBlocked, 80m) };

        var result = QuoteComparisonCalculator.Compute(rfq, [quote], facts, 0m, null, Today);

        Assert.Equal(expectedReason, Assert.Single(result.Lines).ExclusionReason);
        Assert.Null(result.Lines[0].Rank);
    }

    [Fact]
    public void Compute_RejectsWeightsThatDoNotSumToOneHundred()
    {
        var (rfq, _, supplier, _) = CreateRfq();
        var quote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-1", rfq.Id, supplier, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m, false, null, null,
            [new QuoteLineInput(rfq.Lines[0].Id, 10m, 100m, 0m, 0m, QuoteSpecMatch.Match, 1)]);

        var error = Assert.Throws<Construction.Kernel.DomainRuleViolation>(() => QuoteComparisonCalculator.Compute(
            rfq, [quote], new Dictionary<Guid, SupplierComparisonFacts>(), 0m,
            new QuoteComparisonWeights(50m, 20m, 20m), Today));

        Assert.Equal("procurement.comparison_weights_invalid", error.Code);
    }

    [Fact]
    public void Compute_ExcludesLateAndPartiallyMatchingSpecificationQuotes()
    {
        var (rfq, lineId, supplierId, _) = CreateRfq();
        rfq.AddInvitation(supplierId, "email");
        rfq.Send(Guid.NewGuid(), Now);
        rfq.Close(rfq.DeadlineAt);
        var lateQuote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-LATE", rfq.Id, supplierId, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m,
            false, null, null, [new QuoteLineInput(lineId, 10m, 100m, 0m, 0m, QuoteSpecMatch.Match, 1)]);
        rfq.AddQuote(lateQuote, rfq.DeadlineAt.AddMinutes(1), mayCaptureLate: true);

        var result = QuoteComparisonCalculator.Compute(rfq, [lateQuote],
            new Dictionary<Guid, SupplierComparisonFacts> { [supplierId] = new(false, null) }, 0m, null, Today);

        Assert.Equal(QuoteExclusionReason.Late, Assert.Single(result.Lines).ExclusionReason);

        var partialSpecSupplierId = Guid.NewGuid();
        var partialSpecQuote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-PARTIAL", rfq.Id, partialSpecSupplierId, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m,
            false, null, null, [new QuoteLineInput(lineId, 10m, 100m, 0m, 0m, QuoteSpecMatch.Partial, 1)]);
        var specResult = QuoteComparisonCalculator.Compute(rfq, [partialSpecQuote],
            new Dictionary<Guid, SupplierComparisonFacts> { [partialSpecSupplierId] = new(false, null) }, 0m, null, Today);

        Assert.Equal(QuoteExclusionReason.SpecPartial, Assert.Single(specResult.Lines).ExclusionReason);
    }

    [Fact]
    public void Compute_TreatsAnOmittedRequestLineAsAQuoteWithPartialQuantity()
    {
        var rfq = Rfq.Create(Guid.NewGuid(), Construction.Kernel.Tenancy.TenantId.New(), "RFQ-002", Guid.NewGuid(),
            "Two lines", Now.AddDays(1), null, null, Guid.NewGuid(), Now,
            [
                new RfqLineInput(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Cement", 10m, "BAG"),
                new RfqLineInput(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Steel", 5m, "KG")
            ]);
        var supplierId = Guid.NewGuid();
        var quote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-1", rfq.Id, supplierId, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m,
            false, null, null,
            [new QuoteLineInput(rfq.Lines[0].Id, 10m, 100m, 0m, 0m, QuoteSpecMatch.Match, 1)]);

        var result = QuoteComparisonCalculator.Compute(rfq, [quote],
            new Dictionary<Guid, SupplierComparisonFacts> { [supplierId] = new(false, null) }, 0m, null, Today);

        Assert.Equal(QuoteExclusionReason.PartialQuantity, Assert.Single(result.Lines).ExclusionReason);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(106, true)]
    public void Compute_ComparesRecentPricePerMaterialLine(int firstLinePrice, bool expectedAlert)
    {
        var supplierId = Guid.NewGuid();
        var rfq = Rfq.Create(Guid.NewGuid(), Construction.Kernel.Tenancy.TenantId.New(), "RFQ-003",
            Guid.NewGuid(), "Two materials", Now.AddDays(1), Today.AddDays(10), null, Guid.NewGuid(), Now,
            [
                new RfqLineInput(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Cement", 10m, "BAG"),
                new RfqLineInput(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Steel", 5m, "KG")
            ]);
        var firstLineId = rfq.Lines[0].Id;
        var secondLineId = rfq.Lines[1].Id;
        var quote = Quote.Capture(Guid.NewGuid(), rfq.TenantId, "Q-RECENT", rfq.Id, supplierId, null,
            QuoteChannel.Email, "EGP", 1m, Today, Today.AddDays(10), 0, 0m, 0m, 0m, 0m, 0m,
            false, null, null,
            [
                new QuoteLineInput(firstLineId, 10m, firstLinePrice, 0m, 0m, QuoteSpecMatch.Match, 1),
                new QuoteLineInput(secondLineId, 5m, 150m, 0m, 0m, QuoteSpecMatch.Match, 1)
            ]);
        var recentPrices = new Dictionary<Guid, decimal>
        {
            [firstLineId] = 100m,
            [secondLineId] = 200m
        };

        var result = QuoteComparisonCalculator.Compute(
            rfq, [quote],
            new Dictionary<Guid, SupplierComparisonFacts> { [supplierId] = new(false, null) },
            0m, null, Today, recentUnitPriceByRfqLineId: recentPrices);

        Assert.Equal(expectedAlert, Assert.Single(result.Lines).PriceAboveRecent);
    }

    private static (Rfq Rfq, Guid LineId, Guid Supplier1, Guid Supplier2) CreateRfq()
    {
        var rfq = Rfq.Create(Guid.NewGuid(), Construction.Kernel.Tenancy.TenantId.New(), "RFQ-001", Guid.NewGuid(),
            "Test RFQ", Now.AddDays(1), Today.AddDays(5), null, Guid.NewGuid(), Now,
            [new RfqLineInput(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Cement", 10m, "BAG")]);
        var lineId = rfq.Lines[0].Id;
        return (rfq, lineId, Guid.NewGuid(), Guid.NewGuid());
    }

    private static DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);
}
