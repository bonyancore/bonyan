using Construction.Cash.Contracts;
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

    // ── T1: priority calculated from due date (Spec 10 §4.2: 1–4) ─────────────

    [Theory]
    [InlineData(5,  1)] // ≤7 days → critical
    [InlineData(10, 2)] // ≤14 days → high
    [InlineData(20, 3)] // ≤60 days → normal
    [InlineData(45, 3)] // ≤60 days → normal
    [InlineData(90, 4)] // >60 days → low
    public void Create_SetsPriorityFromDueDate(int days, int expectedPriority)
    {
        var p = Build(days);
        Assert.Equal(expectedPriority, p.Priority);
    }

    // ── T2: invalid priority override is rejected ─────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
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
        Assert.Equal(PayableStatuses.Paid, p.Status);
        Assert.Equal(1, p.RowVersion);
    }

    // ── T4: double mark-paid is rejected ──────────────────────────────────────

    [Fact]
    public void MarkPaid_AlreadyPaid_ThrowsDomainRuleViolation()
    {
        var p = Build();
        p.MarkPaid(DateOnly.FromDateTime(DateTime.UtcNow), 50_000m, ActorId, Clock);

        Assert.Throws<DomainRuleViolation>(() =>
            p.MarkPaid(DateOnly.FromDateTime(DateTime.UtcNow), 50_000m, ActorId, Clock));
    }

    [Fact]
    public void RecordPayment_PartialThenFinal_AccumulatesAndTransitionsToPaid()
    {
        var p = Build();
        var d1 = DateOnly.FromDateTime(DateTime.UtcNow);
        var d2 = d1.AddDays(3);

        p.RecordPayment(20_000m, d1, ActorId, Clock);

        Assert.False(p.Paid);
        Assert.Equal(20_000m, p.PaidAmountBase);
        Assert.Equal(d1, p.PaidDate);
        Assert.Equal(PayableStatuses.PartlyPaid, p.Status);

        p.RecordPayment(30_000m, d2, ActorId, Clock);

        Assert.True(p.Paid);
        Assert.Equal(50_000m, p.PaidAmountBase);
        Assert.Equal(d2, p.PaidDate);
        Assert.Equal(PayableStatuses.Paid, p.Status);
    }

    [Fact]
    public void ReversePayment_RevertsPaidToPartlyPaidThenMatched()
    {
        var p = Build();
        var d1 = DateOnly.FromDateTime(DateTime.UtcNow);

        p.RecordPayment(20_000m, d1, ActorId, Clock);
        p.RecordPayment(30_000m, d1, ActorId, Clock);
        Assert.True(p.Paid);

        p.ReversePayment(30_000m, ActorId, Clock);
        Assert.False(p.Paid);
        Assert.Equal(20_000m, p.PaidAmountBase);
        Assert.Equal(PayableStatuses.PartlyPaid, p.Status);

        p.ReversePayment(20_000m, ActorId, Clock);
        Assert.False(p.Paid);
        Assert.Null(p.PaidAmountBase);
        Assert.Null(p.PaidDate);
        Assert.Equal(PayableStatuses.Matched, p.Status);
    }

    // ── T5: dispute lifecycle (BR-CSH-21) ─────────────────────────────────────

    [Fact]
    public void MarkDisputed_AndRestore_RoundTripsStatus()
    {
        var p = Build();
        Assert.Equal(PayableStatuses.Matched, p.Status);

        Assert.True(p.MarkDisputed("quantity mismatch", ActorId, Clock));
        Assert.Equal(PayableStatuses.Disputed, p.Status);
        Assert.Equal(PayableStatuses.Matched, p.PreviousStatus);
        Assert.Equal("quantity mismatch", p.DisputedReason);

        // Already disputed is a no-op.
        Assert.False(p.MarkDisputed("again", ActorId, Clock));

        // Disputed payables cannot be planned or paid.
        Assert.Throws<DomainRuleViolation>(() =>
            p.Plan(2, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)), "x", false, ActorId, Clock));
        Assert.Throws<DomainRuleViolation>(() =>
            p.MarkPaid(DateOnly.FromDateTime(DateTime.UtcNow), 50_000m, ActorId, Clock));

        Assert.True(p.RestoreFromDispute(ActorId, Clock));
        Assert.Equal(PayableStatuses.Matched, p.Status);
        Assert.Null(p.PreviousStatus);
        Assert.Null(p.DisputedReason);
        Assert.False(p.RestoreFromDispute(ActorId, Clock));
    }

    [Fact]
    public void MarkDisputed_RequiresReason()
    {
        var p = Build();
        Assert.Throws<DomainRuleViolation>(() => p.MarkDisputed("  ", ActorId, Clock));
    }

    // ── T6: proposal and finance confirmation (BR-CSH-18/19) ──────────────────

    [Fact]
    public void ProposePlan_SetsProposedDateAndPriority_ThenFinanceConfirms()
    {
        var p = Build(15);
        var proposed = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));

        Assert.True(p.ProposePlan(2, proposed, "supplier request", ActorId, Clock));
        Assert.Equal(2, p.Priority);
        Assert.Equal(proposed, p.ProposedPayDate);
        Assert.Null(p.PlannedPayDate);

        Assert.True(p.Plan(null, null, null, confirm: true, ActorId, Clock));
        Assert.Equal(proposed, p.PlannedPayDate);
        Assert.Equal("supplier request", p.PlannedPayReason);
        Assert.Null(p.ProposedPayDate);
    }

    [Fact]
    public void Plan_DateAfterDueDate_RequiresReason_AndPastDateIsRejected()
    {
        var p = Build(10);
        var afterDue = p.DueDate.AddDays(3);
        Assert.Throws<DomainRuleViolation>(() => p.Plan(null, afterDue, null, false, ActorId, Clock));

        var past = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        Assert.Throws<DomainRuleViolation>(() => p.Plan(null, past, "late", false, ActorId, Clock));

        p.Plan(null, afterDue, "supplier agreement", false, ActorId, Clock);
        Assert.Equal(afterDue, p.PlannedPayDate);
        Assert.Equal("supplier agreement", p.PlannedPayReason);
    }

    // ── T7: posted invoice refreshes the real due date ────────────────────────

    [Fact]
    public void ApplyPosted_UpdatesDueDateAmountAndKeepsDispute()
    {
        var p = Build(30);
        var realDue = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));

        p.ApplyPosted(realDue, 42_000m, "sar", "Invoice INV-9", ActorId, Clock);

        Assert.Equal(realDue, p.DueDate);
        Assert.Equal(42_000m, p.AmountBase);
        Assert.Equal("SAR", p.Currency);
        Assert.Equal("Invoice INV-9", p.Notes);
        Assert.Equal(1, p.RowVersion);

        p.MarkDisputed("price mismatch", ActorId, Clock);
        p.ApplyPosted(realDue.AddDays(2), 43_000m, "SAR", "Invoice INV-9", ActorId, Clock);
        Assert.Equal(PayableStatuses.Disputed, p.Status);
        Assert.Equal(realDue.AddDays(2), p.DueDate);
    }

    // ── T8: proposal rejection and resubmission (BR-CSH-19) ──────────────────

    [Fact]
    public void RejectProposal_ClearsProposal_AndProcurementCanProposeAgain()
    {
        var p = Build(15);
        var first = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
        var second = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(12));

        Assert.Throws<DomainRuleViolation>(() => p.RejectProposal(ActorId, Clock));

        p.ProposePlan(2, first, "supplier request", ActorId, Clock);
        Assert.True(p.RejectProposal(ActorId, Clock));
        Assert.Null(p.ProposedPayDate);
        Assert.Null(p.ProposedPayReason);
        Assert.Null(p.PlannedPayDate);
        Assert.Equal(2, p.Priority);

        Assert.True(p.ProposePlan(null, second, "revised request", ActorId, Clock));
        Assert.Equal(second, p.ProposedPayDate);
        Assert.Equal("revised request", p.ProposedPayReason);
    }

    [Fact]
    public void ApplyPosted_PreservesPlannedAndProposedPaymentPlanning()
    {
        var p = Build(30);
        var planned = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
        var proposed = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(9));

        p.Plan(2, planned, "finance plan", false, ActorId, Clock);
        p.ProposePlan(3, proposed, "supplier request", ActorId, Clock);
        var rowVersionBefore = p.RowVersion;

        p.ApplyPosted(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(20)), 44_000m, "SAR",
            "Invoice INV-10", ActorId, Clock);

        Assert.Equal(planned, p.PlannedPayDate);
        Assert.Equal("finance plan", p.PlannedPayReason);
        Assert.Equal(proposed, p.ProposedPayDate);
        Assert.Equal("supplier request", p.ProposedPayReason);
        Assert.Equal(3, p.Priority);
        Assert.Equal(rowVersionBefore + 1, p.RowVersion);
        Assert.Equal(44_000m, p.AmountBase);
    }
}
