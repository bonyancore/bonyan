using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class ChequeDomainTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Actor = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void IssuedCheque_Lifecycle_DepositAndClear()
    {
        var chq = Cheque.Create(
            Tenant, null, null, "ISSUED", "CHQ-1001", "CIB", "Steel Supplier", null,
            125_000.5m, "egp", new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 15),
            "payable", null, "Steel PO", Actor, Clock);

        Assert.Equal("issued", chq.Direction);
        Assert.Equal("EGP", chq.Currency);
        Assert.Equal("pending", chq.Status);

        chq.MarkDeposited(new DateOnly(2027, 1, 15), "Deposited", Actor, Clock);
        Assert.Equal("deposited", chq.Status);

        chq.MarkCleared(new DateOnly(2027, 1, 16), "Cleared", Actor, Clock);
        Assert.Equal("cleared", chq.Status);

        Assert.Throws<InvalidOperationException>(() =>
            chq.Cancel(new DateOnly(2027, 1, 17), "Too late", Actor, Clock));
    }

    [Fact]
    public void InvalidInputs_Throw()
    {
        Assert.Throws<ArgumentException>(() => Cheque.Create(
            Tenant, null, null, "unknown", "C1", "CIB", "Vendor", null,
            100m, "EGP", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 10),
            null, null, null, Actor, Clock));

        Assert.Throws<ArgumentException>(() => Cheque.Create(
            Tenant, null, null, "received", "C1", "CIB", "Client", null,
            -10m, "EGP", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 10),
            null, null, null, Actor, Clock));

        Assert.Throws<ArgumentException>(() => Cheque.Create(
            Tenant, null, null, "received", "C1", "CIB", "Client", null,
            100m, "EGP", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 10),
            null, null, null, Actor, Clock));
    }
}
