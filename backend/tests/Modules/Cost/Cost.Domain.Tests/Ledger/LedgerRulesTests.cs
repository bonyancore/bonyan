using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Domain.Ledger;
using Construction.Kernel;
using Xunit;

namespace Construction.Cost.Domain.Tests.Ledger;

/// <summary>
/// U01–U04 of the CST-202 plan: the base-amount rounding, the posting-key identity, the sign/measure
/// rules per kind and the FX decision. No database, no clock.
/// </summary>
public sealed class LedgerRulesTests
{
    private const string BaseCurrency = "SAR";

    [Theory]
    [InlineData("100.00005", "1", "100.0001")]
    [InlineData("100.00004", "1", "100.0000")]
    [InlineData("0.00105", "1", "0.0011")]
    [InlineData("1200.5", "0.333333", "400.1663")]
    public void U01_AmountBaseRoundsAwayFromZeroAtFourDecimals(
        string amount, string fx, string expected)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var value = LedgerRules.ToBase(decimal.Parse(amount, culture), decimal.Parse(fx, culture));

        Assert.Equal(decimal.Parse(expected, culture), value);
    }

    [Fact]
    public void U01_RoundingNeverDriftsMoreThanHalfAUnitOfTheFourthDecimal()
    {
        var random = new Random(2026);

        for (var index = 0; index < 5_000; index++)
        {
            var amount = (decimal)random.NextDouble() * 1_000_000m;
            var fx = (decimal)random.NextDouble() * 10m;

            var value = LedgerRules.ToBase(amount, fx);

            Assert.True(Math.Abs(value - (amount * fx)) <= 0.00005m);
        }
    }

    [Theory]
    [InlineData("po:8f0b6c6e-0a4e-4a1e-9b46-0af3c2f6cd11:committed:line1", true)]
    [InlineData("grn:8f0b:accrued:1", true)]
    [InlineData("short", false)]
    [InlineData("", false)]
    [InlineData("PO:8F0B:ACCrued:1", false)]
    [InlineData("po 8f0b accrued", false)]
    public void U02_PostingKeyIsLowercaseAndSegmentBased(string postingKey, bool expected) =>
        Assert.Equal(expected, LedgerRules.IsValidPostingKey(postingKey));

    [Theory]
    [InlineData(EntryKind.Commitment, CostMeasure.Committed)]
    [InlineData(EntryKind.CommitmentRelease, CostMeasure.Committed)]
    [InlineData(EntryKind.Accrual, CostMeasure.Accrued)]
    [InlineData(EntryKind.BackCharge, CostMeasure.Accrued)]
    [InlineData(EntryKind.Invoice, CostMeasure.Invoiced)]
    [InlineData(EntryKind.Payment, CostMeasure.Paid)]
    public void U03_EachKindBelongsToOneMeasure(EntryKind kind, CostMeasure measure) =>
        Assert.Equal(measure, LedgerRules.MeasureFor(kind));

    [Fact]
    public void U03_ReversalTakesTheMeasureOfWhatItCorrects() =>
        Assert.Throws<ArgumentException>(() => LedgerRules.MeasureFor(EntryKind.Reversal));

    [Fact]
    public void U03_APositiveOnlyKindRejectsANegativeAmount()
    {
        var draft = Draft(EntryKind.Invoice, CostMeasure.Invoiced, -10m);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.Validate(draft, BaseCurrency));

        Assert.Equal("cost.entry_sign_invalid", error.Code);
    }

    [Fact]
    public void U03_ANegativeOnlyKindRejectsAPositiveAmount()
    {
        var draft = Draft(EntryKind.CommitmentRelease, CostMeasure.Committed, 10m);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.Validate(draft, BaseCurrency));

        Assert.Equal("cost.entry_sign_invalid", error.Code);
    }

    [Fact]
    public void U03_AMeasureThatDoesNotMatchTheKindIsRejected()
    {
        var draft = Draft(EntryKind.Invoice, CostMeasure.Paid, 10m);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.Validate(draft, BaseCurrency));

        Assert.Equal("cost.entry_measure_mismatch", error.Code);
    }

    [Fact]
    public void U03_AReversalMayCarryAnyMeasure()
    {
        var draft = Draft(EntryKind.Reversal, CostMeasure.Paid, -10m);

        LedgerRules.Validate(draft, BaseCurrency);
    }

    [Fact]
    public void U03_AZeroAmountIsRejected()
    {
        var draft = Draft(EntryKind.Accrual, CostMeasure.Accrued, 0m);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.Validate(draft, BaseCurrency));

        Assert.Equal("cost.entry_amount_zero", error.Code);
    }

    [Fact]
    public void U03_AnUnknownCategoryIsRejected()
    {
        var draft = Draft(EntryKind.Accrual, CostMeasure.Accrued, 10m) with
        {
            CostCategory = "materials"
        };

        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.Validate(draft, BaseCurrency));

        Assert.Equal("cost.entry_category_invalid", error.Code);
    }

    [Fact]
    public void U03_AMissingSourceIsRejected()
    {
        var draft = Draft(EntryKind.Accrual, CostMeasure.Accrued, 10m) with
        {
            SourceType = " "
        };

        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.Validate(draft, BaseCurrency));

        Assert.Equal("cost.entry_source_required", error.Code);
    }

    [Fact]
    public void U04_TheBaseCurrencyIgnoresTheRateAndUsesOne()
    {
        Assert.Equal(1m, LedgerRules.ResolveFxRate("SAR", 2.5m, BaseCurrency));
        Assert.Equal(1m, LedgerRules.ResolveFxRate("sar", null, BaseCurrency));
    }

    [Fact]
    public void U04_ForeignCurrencyWithoutARateIsRejected()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.ResolveFxRate("USD", null, BaseCurrency));

        Assert.Equal("cost.fx_rate_required", error.Code);
    }

    [Fact]
    public void U04_AForeignRateIsUsedAsGiven()
    {
        Assert.Equal(3.75m, LedgerRules.ResolveFxRate("USD", 3.75m, BaseCurrency));
    }

    [Fact]
    public void U04_AnAbsurdRateIsRejected()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            LedgerRules.ResolveFxRate("USD", 2_000_000m, BaseCurrency));

        Assert.Equal("cost.fx_rate_invalid", error.Code);
    }

    private static LedgerEntryDraft Draft(EntryKind kind, CostMeasure measure, decimal amount) => new(
        Guid.CreateVersion7(),
        WorkPackageId: null,
        CostCodeId: null,
        CostCategory: "material",
        measure,
        kind,
        amount,
        BaseCurrency,
        FxRate: null,
        VatAmountBase: 0m,
        PostingDate: new DateOnly(2026, 10, 15),
        SourceType: "manual",
        SourceId: Guid.CreateVersion7(),
        SourceLineId: null,
        SourceVersion: 1,
        PostingKey: "manual:" + Guid.NewGuid().ToString("N") + ":" + measure.ToWireName() + ":1");
}
