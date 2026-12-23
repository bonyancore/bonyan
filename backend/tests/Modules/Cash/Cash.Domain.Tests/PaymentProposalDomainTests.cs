using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

public sealed class PaymentProposalDomainTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Project = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Creator = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Approver = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Accept_Enforces_SoD_And_Sums_Total()
    {
        var items = new[]
        {
            new PaymentProposalItemDto(Guid.NewGuid(), 100_000m, new DateOnly(2027, 1, 10), 1),
            new PaymentProposalItemDto(Guid.NewGuid(), 50_000.25m, new DateOnly(2027, 1, 10), 2),
        };

        var p = PaymentProposal.Create(Tenant, Project, "Week 1 Run", "egp", new DateOnly(2027, 1, 10), items, null, Creator, Clock);
        Assert.Equal("EGP", p.Currency);
        Assert.Equal(150_000.25m, p.TotalAmount);
        Assert.Equal(2, p.GetItems().Count);

        Assert.Throws<InvalidOperationException>(() => p.Accept("Self", Creator, Clock));

        p.Accept("Approved run", Approver, Clock);
        Assert.Equal("accepted", p.Status);
        Assert.Equal(Approver, p.DecidedBy);

        Assert.Throws<InvalidOperationException>(() => p.Cancel(Creator, Clock));
    }

    [Fact]
    public void Reject_Requires_Reason()
    {
        var items = new[] { new PaymentProposalItemDto(Guid.NewGuid(), 1000m, new DateOnly(2027, 1, 10), 1) };
        var p = PaymentProposal.Create(Tenant, Project, "Run 2", "USD", new DateOnly(2027, 1, 10), items, null, Creator, Clock);

        Assert.Throws<ArgumentException>(() => p.Reject("  ", Approver, Clock));
        p.Reject("Insufficient cash floor", Approver, Clock);
        Assert.Equal("rejected", p.Status);
    }
}
