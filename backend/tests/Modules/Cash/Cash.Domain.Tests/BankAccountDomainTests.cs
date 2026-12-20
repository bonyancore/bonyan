using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class BankAccountDomainTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Actor = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Create_NormalizesCurrencyAndMasksAccountNumber()
    {
        var acc = BankAccount.Create(
            Tenant, "Main Operating", "CIB Egypt", "egp", "100023456789", "eg1234",
            "Maadi", 250_000.12345m, new DateOnly(2026, 12, 1), true, "Primary", Actor, Clock);

        Assert.Equal("EGP", acc.Currency);
        Assert.Equal("EG1234", acc.Iban);
        Assert.Equal(250_000.1235m, acc.OpeningBalance);
        Assert.Equal("****6789", acc.FormatAccountNumber(unmasked: false));
        Assert.Equal("100023456789", acc.FormatAccountNumber(unmasked: true));
        Assert.True(acc.IsActive);
        Assert.True(acc.IsDefault);
    }

    [Fact]
    public void Deactivate_ClearsDefaultAndActiveFlags()
    {
        var acc = BankAccount.Create(
            Tenant, "Reserve", "NBE", "USD", "123", null, null, 1000m, null, true, null, Actor, Clock);

        Assert.Equal("****", acc.FormatAccountNumber(unmasked: false));

        acc.Deactivate(Actor, Clock);
        Assert.False(acc.IsActive);
        Assert.False(acc.IsDefault);
    }
}
