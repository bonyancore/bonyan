using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class PayrollPlanDomainTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Actor = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Lifecycle_Planned_Approved_Paid_IsEnforced()
    {
        var p = PayrollPlan.Create(
            Tenant, null, "DIRECT_LABOR", "January site labor",
            new DateOnly(2027, 1, 28), 320_000m, "egp", 45, null, Actor, Clock);

        Assert.Equal("direct_labor", p.Category);
        Assert.Equal("EGP", p.Currency);
        Assert.Equal("planned", p.Status);

        p.UpdatePlanned("January site labor (rev)", null, 330_000m, 48, null, Actor, Clock);
        Assert.Equal(330_000m, p.Amount);
        Assert.Equal(48, p.Headcount);

        Assert.Throws<InvalidOperationException>(() => p.MarkPaid(Actor, Clock));

        p.Approve(Actor, Clock);
        Assert.Equal("approved", p.Status);

        Assert.Throws<InvalidOperationException>(() =>
            p.UpdatePlanned("Tamper", null, 1m, null, null, Actor, Clock));

        p.MarkPaid(Actor, Clock);
        Assert.Equal("paid", p.Status);
        Assert.Throws<InvalidOperationException>(() => p.Cancel(Actor, Clock));
    }

    [Fact]
    public void Rejects_UnknownCategory_Or_NegativeHeadcount()
    {
        Assert.Throws<ArgumentException>(() => PayrollPlan.Create(
            Tenant, null, "bonus", "Bad", new DateOnly(2027, 1, 1), 100m, "EGP", null, null, Actor, Clock));
        Assert.Throws<ArgumentException>(() => PayrollPlan.Create(
            Tenant, null, "site_staff", "Bad", new DateOnly(2027, 1, 1), 100m, "EGP", -1, null, Actor, Clock));
    }
}
