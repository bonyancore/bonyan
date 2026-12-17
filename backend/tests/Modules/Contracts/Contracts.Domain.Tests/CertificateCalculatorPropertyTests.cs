using Construction.Contracts.Core.Domain.Calculation;
using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class CertificateCalculatorPropertyTests
{
    private const int PropertyRuns = 250;

    private static decimal ScaleFactor(int scale) => scale switch
    {
        0 => 1m,
        1 => 10m,
        2 => 100m,
        3 => 1_000m,
        4 => 10_000m,
        _ => throw new ArgumentOutOfRangeException(nameof(scale))
    };

    private static int NormalizeScale(int rawScale) => Math.Abs(rawScale % 5);

    private static decimal ToPct(ushort raw) => (raw % 10_001) / 100m;

    private static decimal ToNonNegativeAmount(ulong raw, int scale)
    {
        var bounded = raw % 1_000_000_000UL;
        return bounded / ScaleFactor(scale);
    }

    private static decimal ToSignedAmount(long raw, int scale)
    {
        var bounded = raw % 1_000_000_000L;
        return bounded / ScaleFactor(scale);
    }

    [Property(MaxTest = PropertyRuns)]
    public void AccountingIdentities_HoldForAllValidInputs(
        long rawWork,
        long rawVariation,
        ushort rawAdvPct,
        ulong rawAdvOutstanding,
        ushort rawRetPct,
        ulong rawRetCap,
        bool hasRetCap,
        ulong rawDeductions,
        ushort rawVatPct,
        int rawScale)
    {
        var scale = NormalizeScale(rawScale);
        var input = new CertificateCalculationInput(
            PeriodWorkTotal: ToSignedAmount(rawWork, scale),
            VariationTotal: ToSignedAmount(rawVariation, scale),
            AdvanceRecoveryPct: ToPct(rawAdvPct),
            AdvanceOutstanding: ToNonNegativeAmount(rawAdvOutstanding, scale),
            RetentionPct: ToPct(rawRetPct),
            RetentionCapRemaining: hasRetCap ? ToNonNegativeAmount(rawRetCap, scale) : null,
            DeductionsTotal: ToNonNegativeAmount(rawDeductions, scale),
            VatRatePct: ToPct(rawVatPct),
            RoundingScale: scale);

        var res = CertificateCalculator.Calculate(input);
        Assert.True(res.IsSuccess);
        var c = res.Value;

        Assert.Equal(input.PeriodWorkTotal + input.VariationTotal, c.Gross);
        Assert.Equal(c.Gross - c.AdvanceRecovery - c.Retention - c.DeductionsTotal, c.Net);
        Assert.Equal(c.Net + c.Vat, c.Payable);
    }

    [Property(MaxTest = PropertyRuns)]
    public void CapsAndNonNegativityInvariants_HoldForAllValidInputs(
        long rawWork,
        long rawVariation,
        ushort rawAdvPct,
        ulong rawAdvOutstanding,
        ushort rawRetPct,
        ulong rawRetCap,
        bool hasRetCap,
        ulong rawDeductions,
        ushort rawVatPct,
        int rawScale)
    {
        var scale = NormalizeScale(rawScale);
        var input = new CertificateCalculationInput(
            ToSignedAmount(rawWork, scale),
            ToSignedAmount(rawVariation, scale),
            ToPct(rawAdvPct),
            ToNonNegativeAmount(rawAdvOutstanding, scale),
            ToPct(rawRetPct),
            hasRetCap ? ToNonNegativeAmount(rawRetCap, scale) : null,
            ToNonNegativeAmount(rawDeductions, scale),
            ToPct(rawVatPct),
            scale);

        var c = CertificateCalculator.Calculate(input).Value;

        Assert.InRange(c.AdvanceRecovery, 0m, input.AdvanceOutstanding);
        Assert.True(c.Retention >= 0m);
        if (input.RetentionCapRemaining.HasValue)
        {
            Assert.True(c.Retention <= input.RetentionCapRemaining.Value);
        }

        if (c.Gross <= 0m)
        {
            Assert.Equal(0m, c.AdvanceRecovery);
            Assert.Equal(0m, c.Retention);
        }

        if (input.AdvanceOutstanding == 0m)
        {
            Assert.Equal(0m, c.AdvanceRecovery);
        }

        Assert.True(c.Vat >= 0m);
        if (c.Net <= 0m)
        {
            Assert.Equal(0m, c.Vat);
        }
    }

    [Property(MaxTest = PropertyRuns)]
    public void ScalePrecisionInvariant_AllRoundedOutputsRespectConfiguredScale(
        ulong rawWork,
        ulong rawVariation,
        ushort rawAdvPct,
        ulong rawAdvOutstanding,
        ushort rawRetPct,
        ulong rawRetCap,
        bool hasRetCap,
        ulong rawDeductions,
        ushort rawVatPct,
        int rawScale)
    {
        var scale = NormalizeScale(rawScale);
        var input = new CertificateCalculationInput(
            ToNonNegativeAmount(rawWork, scale),
            ToNonNegativeAmount(rawVariation, scale),
            ToPct(rawAdvPct),
            ToNonNegativeAmount(rawAdvOutstanding, scale),
            ToPct(rawRetPct),
            hasRetCap ? ToNonNegativeAmount(rawRetCap, scale) : null,
            ToNonNegativeAmount(rawDeductions, scale),
            ToPct(rawVatPct),
            scale);

        var c = CertificateCalculator.Calculate(input).Value;

        Assert.Equal(Math.Round(c.AdvanceRecovery, scale, MidpointRounding.AwayFromZero), c.AdvanceRecovery);
        Assert.Equal(Math.Round(c.Retention, scale, MidpointRounding.AwayFromZero), c.Retention);
        Assert.Equal(Math.Round(c.Vat, scale, MidpointRounding.AwayFromZero), c.Vat);
    }

    [Property(MaxTest = PropertyRuns)]
    public void LineSummation_IsOrderIndependent_AndRoundsOnceAtEnd(
        NonEmptyArray<ushort> rawQtys,
        NonEmptyArray<ushort> rawRates,
        int rawScale,
        int seed)
    {
        var scale = NormalizeScale(rawScale);
        var count = Math.Min(rawQtys.Get.Length, rawRates.Get.Length);
        var lines = new List<CertificateLineValuation>(count);

        for (var i = 0; i < count; i++)
        {
            var qty = (rawQtys.Get[i] % 10_000) / 100m;
            var rate = (rawRates.Get[i] % 50_000) / 100m;
            var valued = CertificateCalculator.CalculateLine(
                new CertificateLineInput(Guid.NewGuid(), "m3", 0m, qty, rate, 1_000m)).Value;
            Assert.Equal(Math.Round(valued.CurrentAmount, 4, MidpointRounding.AwayFromZero), valued.CurrentAmount);
            lines.Add(valued);
        }

        var rng = new System.Random(seed);
        var shuffled = lines.OrderBy(_ => rng.Next()).ToList();

        var totalOriginal = CertificateCalculator.ComputePeriodWorkTotal(lines, scale).Value;
        var totalShuffled = CertificateCalculator.ComputePeriodWorkTotal(shuffled, scale).Value;

        Assert.Equal(totalOriginal, totalShuffled);
        Assert.Equal(Math.Round(totalOriginal, scale, MidpointRounding.AwayFromZero), totalOriginal);
    }

    [Property(MaxTest = PropertyRuns)]
    public void MonotonicityInvariants_HoldForCapsAndDeductions(
        ulong rawWork,
        ushort rawAdvPct,
        ulong rawAdvLow,
        ulong rawAdvDelta,
        ushort rawRetPct,
        ulong rawRetLow,
        ulong rawRetDelta,
        ulong rawDedLow,
        ulong rawDedDelta,
        ushort rawVatPct,
        int rawScale)
    {
        var scale = NormalizeScale(rawScale);
        var work = ToNonNegativeAmount(rawWork, scale);
        var advLow = ToNonNegativeAmount(rawAdvLow, scale);
        var advHigh = advLow + ToNonNegativeAmount(rawAdvDelta, scale);
        var retLow = ToNonNegativeAmount(rawRetLow, scale);
        var retHigh = retLow + ToNonNegativeAmount(rawRetDelta, scale);
        var dedLow = ToNonNegativeAmount(rawDedLow, scale);
        var dedHigh = dedLow + ToNonNegativeAmount(rawDedDelta, scale);
        var advPct = ToPct(rawAdvPct);
        var retPct = ToPct(rawRetPct);
        var vatPct = ToPct(rawVatPct);

        // 1. Increasing advance_outstanding cannot decrease advance_recovery
        var cAdvLow = CertificateCalculator.Calculate(
            new CertificateCalculationInput(work, 0m, advPct, advLow, retPct, null, dedLow, vatPct, scale)).Value;
        var cAdvHigh = CertificateCalculator.Calculate(
            new CertificateCalculationInput(work, 0m, advPct, advHigh, retPct, null, dedLow, vatPct, scale)).Value;
        Assert.True(cAdvHigh.AdvanceRecovery >= cAdvLow.AdvanceRecovery);

        // 2. Increasing retention_cap_remaining cannot decrease retention
        var cRetLow = CertificateCalculator.Calculate(
            new CertificateCalculationInput(work, 0m, advPct, advHigh, retPct, retLow, dedLow, vatPct, scale)).Value;
        var cRetHigh = CertificateCalculator.Calculate(
            new CertificateCalculationInput(work, 0m, advPct, advHigh, retPct, retHigh, dedLow, vatPct, scale)).Value;
        Assert.True(cRetHigh.Retention >= cRetLow.Retention);

        // 3. Increasing deductions cannot increase net or payable
        var cDedLow = CertificateCalculator.Calculate(
            new CertificateCalculationInput(work, 0m, advPct, advHigh, retPct, null, dedLow, vatPct, scale)).Value;
        var cDedHigh = CertificateCalculator.Calculate(
            new CertificateCalculationInput(work, 0m, advPct, advHigh, retPct, null, dedHigh, vatPct, scale)).Value;
        Assert.True(cDedHigh.Net <= cDedLow.Net);
        Assert.True(cDedHigh.Payable <= cDedLow.Payable);
    }

    [Property(MaxTest = PropertyRuns)]
    public void ReproducibilityInvariant_RecalculateFromSnapshotMatchesOriginalExactly(
        long rawWork,
        long rawVariation,
        ushort rawAdvPct,
        ulong rawAdvOutstanding,
        ushort rawRetPct,
        ulong rawRetCap,
        bool hasRetCap,
        ulong rawDeductions,
        ushort rawVatPct,
        int rawScale)
    {
        var scale = NormalizeScale(rawScale);
        var input = new CertificateCalculationInput(
            ToSignedAmount(rawWork, scale),
            ToSignedAmount(rawVariation, scale),
            ToPct(rawAdvPct),
            ToNonNegativeAmount(rawAdvOutstanding, scale),
            ToPct(rawRetPct),
            hasRetCap ? ToNonNegativeAmount(rawRetCap, scale) : null,
            ToNonNegativeAmount(rawDeductions, scale),
            ToPct(rawVatPct),
            scale);

        var original = CertificateCalculator.Calculate(input).Value;
        var replayed = CertificateCalculator.RecalculateFromSnapshot(original.CalcInputsJson, original.FormulaVersion);

        Assert.True(replayed.IsSuccess);
        Assert.Equal(original, replayed.Value);
    }
}

