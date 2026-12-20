using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class PlannedCashItemDomainTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Actor = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Lifecycle_Update_And_Realize_Enforced()
    {
        var item = PlannedCashItem.Create(
            Tenant, null, "OUTFLOW", "OVERHEAD", "Office rent",
            new DateOnly(2027, 1, 5), 45_000m, "egp", "COMMITTED", null, Actor, Clock);

        Assert.Equal("outflow", item.Direction);
        Assert.Equal("overhead", item.Category);
        Assert.Equal("committed", item.Confidence);
        Assert.Equal("EGP", item.Currency);

        item.UpdatePlanned("Office rent Q1", null, 46_000m, "expected", "Updated", Actor, Clock);
        Assert.Equal(46_000m, item.Amount);
        Assert.Equal("expected", item.Confidence);

        item.MarkRealized(Actor, Clock);
        Assert.Equal("realized", item.Status);
        Assert.Throws<InvalidOperationException>(() => item.Cancel(Actor, Clock));
    }

    [Fact]
    public void Invalid_Direction_Or_Category_Throws()
    {
        Assert.Throws<ArgumentException>(() => PlannedCashItem.Create(
            Tenant, null, "sideways", "overhead", "Bad", new DateOnly(2027, 1, 5), 10m, "EGP", "expected", null, Actor, Clock));
        Assert.Throws<ArgumentException>(() => PlannedCashItem.Create(
            Tenant, null, "outflow", "party", "Bad", new DateOnly(2027, 1, 5), 10m, "EGP", "expected", null, Actor, Clock));
    }
}
