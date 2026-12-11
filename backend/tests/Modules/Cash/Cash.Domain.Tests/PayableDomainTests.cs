using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>
/// CSH-201 domain: proves Payable business rules without any infrastructure.
/// </summary>
public sealed class PayableDomainTests
{
    private static readonly IClock Clock = new SystemClock();
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();

    private static Payable Build(int daysUntilDue = 30) =>
        Payable.Create(TenantId, ProjectId, "supplier_invoice", Guid.NewGuid(), 1,
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(daysUntilDue)),
            50_000m, "SAR", ActorId, Clock);

    // ── T1: priority calculated from due date ─────────────────────────────────

    [Theory]
    [InlineData(5,  1)] // ≤7 days → urgent
    [InlineData(10, 2)] // ≤14 days → high
    [InlineData(20, 3)] // ≤30 days → normal
    [InlineData(45, 4)] // ≤60 days → low
    [InlineData(90, 5)] // >60 days → very low
    public void Create_SetsPriorityFromDueDate(int days, int expectedPriority)
    {
        var p = Build(days);
        Assert.Equal(expectedPriority, p.Priority);
    }

    // ── T2: invalid priority override is rejected ─────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Create_InvalidPriority_ThrowsDomainRuleViolation(int priority)
    {
        Assert.Throws<DomainRuleViolation>(() =>
            Payable.Create(TenantId, ProjectId, "supplier_invoice", Guid.NewGuid(), 1,
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
                50_000m, "SAR", ActorId, Clock, priorityOverride: priority));
    }

    // ── T3: MarkPaid sets paid flag ───────────────────────────────────────────

    [Fact]
    public void MarkPaid_SetsPaidAndDate()
    {
        var p = Build();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);

        p.MarkPaid(date, 49_500m, ActorId, Clock);

        Assert.True(p.Paid);
        Assert.Equal(date, p.PaidDate);
        Assert.Equal(49_500m, p.PaidAmountBase);
        Assert.Equal(1, p.RowVersion);
    }

    // ── T4: double mark-paid is rejected ─────────────────────────────────────

    [Fact]
    public void MarkPaid_AlreadyPaid_ThrowsDomainRuleViolation()
    {
        var p = Build();
        p.MarkPaid(DateOnly.FromDateTime(DateTime.UtcNow), 50_000m, ActorId, Clock);

        Assert.Throws<DomainRuleViolation>(() =>
            p.MarkPaid(DateOnly.FromDateTime(DateTime.UtcNow), 50_000m, ActorId, Clock));
    }
}
