using System.Diagnostics;
using Construction.Contracts.Contracts;
using Construction.Contracts.Core.Domain.Calculation;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class CertificateCalculatorTests
{
    [Fact]
    public void Calculate_G1_GoldenProjectPa04_MatchesSpec09ExactFigures()
    {
        var input = new CertificateCalculationInput(
            PeriodWorkTotal: 2_360_500m,
            VariationTotal: 85_000m,
            AdvanceRecoveryPct: 10m,
            AdvanceOutstanding: 10_000_000m,
            RetentionPct: 5m,
            RetentionCapRemaining: null,
            DeductionsTotal: 15_000m,
            VatRatePct: 14m,
            RoundingScale: 0);

        var result = CertificateCalculator.Calculate(input);

        Assert.True(result.IsSuccess);
        var calc = result.Value;
        Assert.Equal(2_445_500m, calc.Gross);
        Assert.Equal(244_550m, calc.AdvanceRecovery);
        Assert.Equal(122_275m, calc.Retention);
        Assert.Equal(2_063_675m, calc.Net);
        Assert.Equal(288_915m, calc.Vat); // 2,063,675 * 0.14 = 288,914.50 -> 288,915 (half away from zero)
        Assert.Equal(2_352_590m, calc.Payable);
        Assert.Equal(CertificateCalculator.FormulaVersion, calc.FormulaVersion);
        Assert.Equal("EGP", calc.Currency);
    }

    [Fact]
    public void Calculate_G2_AdvanceCap_CapsRecoveryAtOutstandingBalance()
    {
        var input = new CertificateCalculationInput(
            PeriodWorkTotal: 2_360_500m,
            VariationTotal: 85_000m,
            AdvanceRecoveryPct: 10m,
            AdvanceOutstanding: 100_000m,
            RetentionPct: 5m,
            RetentionCapRemaining: null,
            DeductionsTotal: 15_000m,
            VatRatePct: 14m,
            RoundingScale: 0);

        var result = CertificateCalculator.Calculate(input);

        Assert.True(result.IsSuccess);
        var calc = result.Value;
        Assert.Equal(2_445_500m, calc.Gross);
        Assert.Equal(100_000m, calc.AdvanceRecovery);
        Assert.Equal(122_275m, calc.Retention);
        Assert.Equal(2_208_225m, calc.Net);
        Assert.Equal(309_152m, calc.Vat); // 2,208,225 * 0.14 = 309,151.50 -> 309,152
        Assert.Equal(2_517_377m, calc.Payable);
    }

    [Fact]
    public void ComputeCertificationDifference_G3_MatchesSpec09ExactFigures()
    {
        var submitted = CertificateCalculator.Calculate(new CertificateCalculationInput(
            2_360_500m, 85_000m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 0)).Value;

        var certified = CertificateCalculator.Calculate(new CertificateCalculationInput(
            2_290_500m, 55_000m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 0)).Value;

        Assert.Equal(2_345_500m, certified.Gross);
        Assert.Equal(234_550m, certified.AdvanceRecovery);
        Assert.Equal(117_275m, certified.Retention);
        Assert.Equal(1_978_675m, certified.Net);
        Assert.Equal(277_015m, certified.Vat);
        Assert.Equal(2_255_690m, certified.Payable);

        var diffResult = CertificateCalculator.ComputeCertificationDifference(submitted, certified);
        Assert.True(diffResult.IsSuccess);
        Assert.Equal(100_000m, diffResult.Value.DifferenceGross);
        Assert.Equal(96_900m, diffResult.Value.DifferencePayable);
    }

    [Fact]
    public void Calculate_Section67EdgeVariants_MatchSpec09ExactFigures()
    {
        // Variant 1: retention_cap_remaining = 50,000
        var retCap = CertificateCalculator.Calculate(new CertificateCalculationInput(
            2_360_500m, 85_000m, 10m, 10_000_000m, 5m, 50_000m, 15_000m, 14m, 0)).Value;
        Assert.Equal(50_000m, retCap.Retention);

        // Variant 2: gross = 0 -> all zero, VAT = 0
        var zeroGross = CertificateCalculator.Calculate(new CertificateCalculationInput(
            0m, 0m, 10m, 100_000m, 5m, 50_000m, 0m, 14m, 0)).Value;
        Assert.Equal(0m, zeroGross.Gross);
        Assert.Equal(0m, zeroGross.AdvanceRecovery);
        Assert.Equal(0m, zeroGross.Retention);
        Assert.Equal(0m, zeroGross.Net);
        Assert.Equal(0m, zeroGross.Vat);
        Assert.Equal(0m, zeroGross.Payable);

        // Variant 3: rounding_scale = 2 on G1 -> VAT = 288,914.50
        var scale2 = CertificateCalculator.Calculate(new CertificateCalculationInput(
            2_360_500m, 85_000m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 2)).Value;
        Assert.Equal(288_914.50m, scale2.Vat);

        // Variant 4: client certification at gross 2,300,000 -> difference_gross = 145,500
        var submittedG1 = CertificateCalculator.Calculate(new CertificateCalculationInput(
            2_360_500m, 85_000m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 0)).Value;
        var cert2300k = CertificateCalculator.Calculate(new CertificateCalculationInput(
            2_300_000m, 0m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 0)).Value;
        var diff = CertificateCalculator.ComputeCertificationDifference(submittedG1, cert2300k).Value;
        Assert.Equal(145_500m, diff.DifferenceGross);
    }

    [Fact]
    public void Calculate_NegativeGrossAndNegativeNet_EnforceZeroRecoveriesAndZeroVat()
    {
        var negGross = CertificateCalculator.Calculate(new CertificateCalculationInput(
            -1_000m, 0m, 10m, 50_000m, 5m, 50_000m, 200m, 14m, 0)).Value;

        Assert.Equal(-1_000m, negGross.Gross);
        Assert.Equal(0m, negGross.AdvanceRecovery);
        Assert.Equal(0m, negGross.Retention);
        Assert.Equal(-1_200m, negGross.Net);
        Assert.Equal(0m, negGross.Vat);
        Assert.Equal(-1_200m, negGross.Payable);

        var negNet = CertificateCalculator.Calculate(new CertificateCalculationInput(
            1_000m, 0m, 10m, 50_000m, 5m, null, 2_000m, 14m, 0)).Value;

        Assert.Equal(1_000m, negNet.Gross);
        Assert.Equal(100m, negNet.AdvanceRecovery);
        Assert.Equal(50m, negNet.Retention);
        Assert.Equal(-1_150m, negNet.Net);
        Assert.Equal(0m, negNet.Vat);
        Assert.Equal(-1_150m, negNet.Payable);
    }

    [Fact]
    public void Calculate_MidpointRounding_UsesHalfAwayFromZeroNotBankersRounding()
    {
        // 25 * 10% = 2.5 -> at scale 0 must round to 3 (not banker's 2)
        var res = CertificateCalculator.Calculate(new CertificateCalculationInput(
            25m, 0m, 10m, 1_000m, 0m, null, 0m, 0m, 0)).Value;
        Assert.Equal(3m, res.AdvanceRecovery);

        // 1.25 * 10% = 0.125 -> at scale 2 must round to 0.13 (not banker's 0.12)
        var res2 = CertificateCalculator.Calculate(new CertificateCalculationInput(
            1.25m, 0m, 10m, 1_000m, 0m, null, 0m, 0m, 2)).Value;
        Assert.Equal(0.13m, res2.AdvanceRecovery);
    }

    [Fact]
    public void CalculateLine_And_ComputePeriodWorkTotal_RoundLinesTo4DecimalsAndSumOnce()
    {
        var boqId = Guid.NewGuid();
        var line1 = CertificateCalculator.CalculateLine(
            new CertificateLineInput(boqId, "m3", 10m, 1.11115m, 0.3m, 12m)).Value;
        var line2 = CertificateCalculator.CalculateLine(
            new CertificateLineInput(boqId, "m3", 5m, 1.11115m, 0.3m, 6m)).Value;

        // 1.11115 * 0.3 = 0.333345 -> 4 decimals = 0.3333
        Assert.Equal(0.3333m, line1.CurrentAmount);
        Assert.Equal("M3", line1.UnitCode);
        Assert.False(line1.OverBoq);
        Assert.True(line2.OverBoq); // 5 + 1.11115 = 6.11115 > 6

        // Sum = 0.3333 + 0.3333 = 0.6666 -> rounded once at scale 0 = 1
        // (whereas rounding each line to scale 0 first would give 0 + 0 = 0)
        var total = CertificateCalculator.ComputePeriodWorkTotal([line1, line2], roundingScale: 0);
        Assert.True(total.IsSuccess);
        Assert.Equal(1m, total.Value);
    }

    [Fact]
    public void ComputeRetentionCapRemaining_ComputesCapAndHandlesUncapped()
    {
        var uncapped = CertificateCalculator.ComputeRetentionCapRemaining(1_000_000m, null, 100_000m, 0);
        Assert.True(uncapped.IsSuccess);
        Assert.Null(uncapped.Value);

        var capped = CertificateCalculator.ComputeRetentionCapRemaining(1_000_000m, 5m, 35_000m, 0);
        Assert.True(capped.IsSuccess);
        Assert.Equal(15_000m, capped.Value);

        var exhausted = CertificateCalculator.ComputeRetentionCapRemaining(1_000_000m, 5m, 60_000m, 0);
        Assert.True(exhausted.IsSuccess);
        Assert.Equal(0m, exhausted.Value);
    }

    [Fact]
    public void RecalculateFromSnapshot_ReproducesExactResult_AndRejectsUnsupportedFormulaOrBadJson()
    {
        var input = new CertificateCalculationInput(
            2_360_500m, 85_000m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 0, "egp");

        var original = CertificateCalculator.Calculate(input).Value;
        var replayed = CertificateCalculator.RecalculateFromSnapshot(original.CalcInputsJson, original.FormulaVersion);

        Assert.True(replayed.IsSuccess);
        Assert.Equal(original, replayed.Value);

        var badVersion = CertificateCalculator.RecalculateFromSnapshot(original.CalcInputsJson, "CC-CERT-99");
        Assert.True(badVersion.IsFailure);
        Assert.Equal(ContractsErrorCodes.CalcFormulaUnsupported, badVersion.Error.Code);

        var badJson = CertificateCalculator.RecalculateFromSnapshot("{not-valid-json", CertificateCalculator.FormulaVersion);
        Assert.True(badJson.IsFailure);
        Assert.Equal(ContractsErrorCodes.CalcSnapshotInvalid, badJson.Error.Code);
    }

    [Theory]
    [InlineData(-1, 0, 0, 0, 0, 0)]
    [InlineData(0, -1, 0, 0, 0, 0)]
    [InlineData(0, 0, -1, 0, 0, 0)]
    [InlineData(0, 0, 101, 0, 0, 0)]
    [InlineData(0, 0, 0, 101, 0, 0)]
    [InlineData(0, 0, 0, 0, 101, 0)]
    [InlineData(0, 0, 0, 0, 0, 5)]
    [InlineData(0, 0, 0, 0, 0, -1)]
    public void Calculate_InvalidInputs_ReturnsCalcInvalidInputError(
        decimal advanceOutstanding,
        decimal deductions,
        decimal advancePct,
        decimal retentionPct,
        decimal vatPct,
        int scale)
    {
        var input = new CertificateCalculationInput(
            1_000m, 0m, advancePct, advanceOutstanding, retentionPct, null, deductions, vatPct, scale);

        var result = CertificateCalculator.Calculate(input);
        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.CalcInvalidInput, result.Error.Code);
    }

    [Fact]
    public void Calculate_PureFunctionLatency_CompletesWellUnder5Ms()
    {
        var input = new CertificateCalculationInput(
            2_360_500m, 85_000m, 10m, 10_000_000m, 5m, null, 15_000m, 14m, 0);

        // Warm up JIT & System.Text.Json metadata
        _ = CertificateCalculator.Calculate(input);

        var sw = Stopwatch.StartNew();
        var result = CertificateCalculator.Calculate(input);
        sw.Stop();

        Assert.True(result.IsSuccess);
        Assert.True(sw.Elapsed < TimeSpan.FromMilliseconds(5),
            $"Pure CertificateCalculator.Calculate took {sw.Elapsed.TotalMilliseconds:F3} ms (>= 5 ms).");
    }
}

