using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>
/// CSH-201 domain: proves Receivable business rules without any infrastructure.
/// </summary>
public sealed class ReceivableDomainTests
{
    private static readonly IClock Clock = new SystemClock();
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();

    private static Receivable Build(int probability = 85) =>
        Receivable.Create(TenantId, ProjectId, "payment_cert", Guid.NewGuid(), 1,
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            100_000m, "SAR", probability, ActorId, Clock);

    // ── T1: confidence classification ────────────────────────────────────────

    [Theory]
    [InlineData(80,  "high")]
    [InlineData(79,  "medium")]
    [InlineData(50,  "medium")]
    [InlineData(49,  "low")]
    [InlineData(0,   "low")]
    [InlineData(100, "high")]
    public void Create_SetsConfidenceFromProbability(int pct, string expected)
    {
        var r = Build(pct);
        Assert.Equal(expected, r.Confidence);
        Assert.Equal(pct, r.ProbabilityPct);
    }

    // ── T2: invalid probability is rejected ──────────────────────────────────

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Create_InvalidProbability_ThrowsDomainRuleViolation(int pct)
    {
        Assert.Throws<DomainRuleViolation>(() => Build(pct));
    }

    // ── T3: MarkReceived sets received flag ───────────────────────────────────

    [Fact]
    public void MarkReceived_SetsReceivedAndDate()
    {
        var r = Build();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);

        r.MarkReceived(date, 98_000m, ActorId, Clock);

        Assert.True(r.Received);
        Assert.Equal(date, r.ReceivedDate);
        Assert.Equal(98_000m, r.ReceivedAmountBase);
        Assert.Equal(1, r.RowVersion);
    }

    // ── T4: double mark-received is rejected ─────────────────────────────────

    [Fact]
    public void MarkReceived_AlreadyReceived_ThrowsDomainRuleViolation()
    {
        var r = Build();
        r.MarkReceived(DateOnly.FromDateTime(DateTime.UtcNow), 100_000m, ActorId, Clock);

        Assert.Throws<DomainRuleViolation>(() =>
            r.MarkReceived(DateOnly.FromDateTime(DateTime.UtcNow), 100_000m, ActorId, Clock));
    }

    // ── T6: partial receipts accumulate until fully collected ─────────────────

    [Fact]
    public void RecordReceipt_PartialThenFull_AccumulatesAndCompletes()
    {
        var r = Build();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);

        r.RecordReceipt(date, 40_000m, ActorId, Clock);
        Assert.False(r.Received);
        Assert.Equal(40_000m, r.ReceivedAmountBase);

        r.RecordReceipt(date, 60_000m, ActorId, Clock);
        Assert.True(r.Received);
        Assert.Equal(100_000m, r.ReceivedAmountBase);
        Assert.Equal(2, r.RowVersion);
    }

    // ── T7: receipt above the outstanding amount is rejected ─────────────────

    [Fact]
    public void RecordReceipt_ExceedsOutstanding_ThrowsDomainRuleViolation()
    {
        var r = Build();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        r.RecordReceipt(date, 70_000m, ActorId, Clock);

        Assert.Throws<DomainRuleViolation>(() =>
            r.RecordReceipt(date, 40_000m, ActorId, Clock));
    }

    // ── T5: UpdateProbability changes confidence ──────────────────────────────

    [Fact]
    public void UpdateProbability_ChangesConfidenceAndBumpsRowVersion()
    {
        var r = Build(90); // high
        r.UpdateProbability(40, ActorId, Clock); // → low

        Assert.Equal(40, r.ProbabilityPct);
        Assert.Equal("low", r.Confidence);
        Assert.Equal(1, r.RowVersion);
    }
}
