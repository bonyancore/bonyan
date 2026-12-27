using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Contracts;
using Construction.Kernel;
using Xunit;

namespace Construction.Cost.Domain.Tests.Contracts;

public sealed class ContractsCostRulesTests
{
    private static readonly Guid WpA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid WpB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid WpC = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void RevenueTotals_AcceptsConsistentCertificate()
    {
        var amounts = ContractsCostRules.ValidateRevenueAmounts(
            certifiedGross: 1_000.00005m,
            certifiedRetention: 50m,
            certifiedAdvanceRecovery: 100m,
            certifiedNet: 800m,
            certifiedVat: 120m,
            certifiedPayable: 920m);

        Assert.Equal(1_000.0001m, amounts.Gross);
        Assert.Equal(920m, amounts.Payable);
        Assert.Equal(920m, amounts.Net + amounts.Vat);
    }

    [Fact]
    public void RevenueTotals_RejectsPayableThatDoesNotEqualNetPlusVat()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            ContractsCostRules.ValidateRevenueAmounts(1_000m, 50m, 100m, 800m, 120m, 921m));

        Assert.Equal(CostErrorCodes.LineInvalid, error.Code);
    }

    [Fact]
    public void RevenueTotals_RejectsNetAboveGrossLessRetentionAndAdvance()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            ContractsCostRules.ValidateRevenueAmounts(1_000m, 50m, 100m, 900m, 120m, 1_020m));

        Assert.Equal(CostErrorCodes.LineInvalid, error.Code);
    }

    [Fact]
    public void RevenueTotals_RejectsNegativeAmounts()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            ContractsCostRules.ValidateRevenueAmounts(-1m, 0m, 0m, -1m, 0m, -1m));

        Assert.Equal(CostErrorCodes.LineInvalid, error.Code);
    }

    [Fact]
    public void Allocation_KeepsExactLinesAndSumsToGross()
    {
        var lines = ContractsCostRules.AllocateRevenue(
            100m,
            [
                new RevenueLineAllocation(WpB, 60m),
                new RevenueLineAllocation(WpA, 40m)
            ]);

        Assert.Equal(2, lines.Count);
        Assert.Equal(100m, lines.Sum(line => line.Amount));
        Assert.Equal(40m, lines.Single(line => line.WorkPackageId == WpA).Amount);
        Assert.Equal(60m, lines.Single(line => line.WorkPackageId == WpB).Amount);
    }

    [Fact]
    public void Allocation_AbsorbsRoundingResidualInLargestLineWithDeterministicTieBreak()
    {
        // 33.3333 + 33.3333 + 33.3333 = 99.9999; the residual 0.0001 goes to the first work
        // package by id because all three amounts tie.
        var lines = ContractsCostRules.AllocateRevenue(
            100m,
            [
                new RevenueLineAllocation(WpC, 33.3333m),
                new RevenueLineAllocation(WpA, 33.3333m),
                new RevenueLineAllocation(WpB, 33.3333m)
            ]);

        Assert.Equal(100m, lines.Sum(line => line.Amount));
        Assert.Equal(33.3334m, lines.Single(line => line.WorkPackageId == WpA).Amount);
        Assert.Equal(33.3333m, lines.Single(line => line.WorkPackageId == WpB).Amount);
        Assert.Equal(33.3333m, lines.Single(line => line.WorkPackageId == WpC).Amount);
    }

    [Fact]
    public void Allocation_RejectsDifferenceBeyondRoundingTolerance()
    {
        var error = Assert.Throws<DomainRuleViolation>(() =>
            ContractsCostRules.AllocateRevenue(
                100m,
                [
                    new RevenueLineAllocation(WpA, 40m),
                    new RevenueLineAllocation(WpB, 40m)
                ]));

        Assert.Equal(CostErrorCodes.LineInvalid, error.Code);
    }

    [Fact]
    public void Allocation_UsesUnallocatedLineWhenGrossIsPositiveAndNoLinesExist()
    {
        var lines = ContractsCostRules.AllocateRevenue(250m, []);

        var line = Assert.Single(lines);
        Assert.Null(line.WorkPackageId);
        Assert.Equal(250m, line.Amount);
    }

    [Fact]
    public void Allocation_ZeroGrossAndNoLines_IsEmpty()
    {
        Assert.Empty(ContractsCostRules.AllocateRevenue(0m, []));
    }

    [Fact]
    public void Allocation_RejectsEmptyWorkPackageAndNegativeLine()
    {
        var emptyWp = Assert.Throws<DomainRuleViolation>(() =>
            ContractsCostRules.AllocateRevenue(10m, [new RevenueLineAllocation(Guid.Empty, 10m)]));
        Assert.Equal(CostErrorCodes.LineInvalid, emptyWp.Code);

        var negative = Assert.Throws<DomainRuleViolation>(() =>
            ContractsCostRules.AllocateRevenue(10m, [new RevenueLineAllocation(WpA, -1m)]));
        Assert.Equal(CostErrorCodes.LineInvalid, negative.Code);
    }

    [Theory]
    [InlineData("addition", "addition")]
    [InlineData(" Omission ", "omission")]
    [InlineData("Substitution", "substitution")]
    public void VariationType_IsNormalized(string input, string expected) =>
        Assert.Equal(expected, ContractsCostRules.NormalizeVariationType(input));

    [Fact]
    public void VariationType_UnknownIsRejected()
    {
        var error = Assert.Throws<DomainRuleViolation>(() => ContractsCostRules.NormalizeVariationType("change"));

        Assert.Equal(CostErrorCodes.LineInvalid, error.Code);
    }

    [Theory]
    [InlineData("sar", "SAR")]
    [InlineData(" usd ", "USD")]
    public void Currency_IsNormalizedToThreeUpperCaseLetters(string input, string expected) =>
        Assert.Equal(expected, ContractsCostRules.NormalizeCurrency(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("USDD")]
    public void Currency_InvalidLengthIsRejected(string? input)
    {
        var error = Assert.Throws<DomainRuleViolation>(() => ContractsCostRules.NormalizeCurrency(input));

        Assert.Equal(CostErrorCodes.CurrencyNotSupported, error.Code);
    }
}
