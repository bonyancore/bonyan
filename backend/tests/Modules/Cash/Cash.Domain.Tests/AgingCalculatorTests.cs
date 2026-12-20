using Construction.Cash.Core.Domain;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class AgingCalculatorTests
{
    [Fact]
    public void Build_Buckets_And_Separates_Currencies()
    {
        var asOf = new DateOnly(2026, 12, 19);
        var items = new (string, DateOnly, decimal)[]
        {
            ("EGP", asOf.AddDays(5), 100m),      // current
            ("EGP", asOf.AddDays(-10), 200m),    // 1_30
            ("EGP", asOf.AddDays(-45), 300m),    // 31_60
            ("EGP", asOf.AddDays(-75), 400m),    // 61_90
            ("EGP", asOf.AddDays(-120), 500m),   // over_90
            ("USD", asOf.AddDays(-15), 1000m),   // 1_30 in USD
        };

        var report = AgingCalculator.Build("payables", asOf, null, items);

        Assert.Equal(2, report.ByCurrency.Count);
        var egp = report.ByCurrency.Single(c => c.Currency == "EGP");
        Assert.Equal(1500m, egp.TotalAmount);
        Assert.Equal(5, egp.TotalCount);
        Assert.Equal(100m, egp.Buckets.Single(b => b.Bucket == "current").Amount);
        Assert.Equal(200m, egp.Buckets.Single(b => b.Bucket == "1_30").Amount);
        Assert.Equal(300m, egp.Buckets.Single(b => b.Bucket == "31_60").Amount);
        Assert.Equal(400m, egp.Buckets.Single(b => b.Bucket == "61_90").Amount);
        Assert.Equal(500m, egp.Buckets.Single(b => b.Bucket == "over_90").Amount);

        var usd = report.ByCurrency.Single(c => c.Currency == "USD");
        Assert.Equal(1000m, usd.TotalAmount);
        Assert.Equal(1, usd.TotalCount);
    }
}
