using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class CommitmentDomainTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Project = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Actor = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Partial_And_Full_Settlement_Transitions_Correctly()
    {
        var c = Commitment.Create(
            Tenant, Project, "purchase_order", Guid.NewGuid(), "PO-2026-01",
            "Rebar Corp", null, 500_000m, "egp", new DateOnly(2027, 2, 1), null, Actor, Clock);

        Assert.Equal("EGP", c.Currency);
        Assert.Equal("open", c.Status);
        Assert.Equal(500_000m, c.RemainingAmount);

        c.ApplySettlement(200_000m, "First invoice", Actor, Clock);
        Assert.Equal("partially_settled", c.Status);
        Assert.Equal(300_000m, c.RemainingAmount);

        Assert.Throws<ArgumentException>(() => c.ApplySettlement(300_001m, "Too much", Actor, Clock));

        c.ApplySettlement(300_000m, "Final invoice", Actor, Clock);
        Assert.Equal("settled", c.Status);
        Assert.Equal(0m, c.RemainingAmount);

        Assert.Throws<InvalidOperationException>(() => c.Cancel("Too late", Actor, Clock));
    }

    [Fact]
    public void Cancel_Zeros_Remaining_Amount()
    {
        var c = Commitment.Create(
            Tenant, Project, "manual", null, null,
            "Temp Vendor", null, 75_000m, "USD", new DateOnly(2027, 1, 20), null, Actor, Clock);

        c.Cancel("Cancelled PO", Actor, Clock);
        Assert.Equal("cancelled", c.Status);
        Assert.Equal(0m, c.RemainingAmount);
    }
}
