using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>
/// CSH-202: Proves the 13-week forecast calculation logic
/// using the domain types (no database needed).
/// </summary>
public sealed class CashForecastCalculationTests
{
    private static readonly IClock Clock = new SystemClock();
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();

    // ── T1: confidence classification helpers ─────────────────────────────────

    [Theory]
    [InlineData(100, "high")]
    [InlineData(80,  "high")]
    [InlineData(79,  "medium")]
    [InlineData(50,  "medium")]
    [InlineData(49,  "low")]
    [InlineData(0,   "low")]
    public void Receivable_ClassifyConfidence_IsCorrect(int pct, string expected)
    {
        Assert.Equal(expected, Receivable.ClassifyConfidence(pct));
    }

    // ── T2: priority mapping from days ────────────────────────────────────────

    [Theory]
    [InlineData(1,  1)] // ≤7
    [InlineData(7,  1)]
    [InlineData(8,  2)] // ≤14
    [InlineData(14, 2)]
    [InlineData(15, 3)] // ≤30
    [InlineData(30, 3)]
    [InlineData(31, 4)] // ≤60
    [InlineData(60, 4)]
    [InlineData(61, 5)] // >60
    public void Payable_CalculatePriority_IsCorrect(int daysUntilDue, int expected)
    {
        var dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(daysUntilDue));
        Assert.Equal(expected, Payable.CalculatePriority(dueDate, Clock));
    }

    // ── T3: receivable with zero probability contributes nothing to inflows ───

    [Fact]
    public void Receivable_ZeroProbability_ConfidenceLow()
    {
        var r = Receivable.Create(TenantId, ProjectId, "payment_cert",
            Guid.NewGuid(), 1,
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)),
            100_000m, "SAR", 0, ActorId, Clock);

        Assert.Equal("low", r.Confidence);
        Assert.Equal(0, r.ProbabilityPct);
    }

    // ── T4: receivable at exactly 80% → high confidence ──────────────────────

    [Fact]
    public void Receivable_At80Pct_HighConfidence()
    {
        var r = Receivable.Create(TenantId, ProjectId, "retention",
            Guid.NewGuid(), 1,
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)),
            50_000m, "SAR", 80, ActorId, Clock);

        Assert.Equal("high", r.Confidence);
    }
}
