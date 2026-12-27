using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>CSH-208 boundaries for scheduled Cash alerts and idempotent dedupe keys.</summary>
public sealed class ScheduledCashAlertRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 7, 0, 0, TimeSpan.Zero);
    private static readonly IClock Clock = new SystemClock(new FixedTimeProvider(Now));
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Project = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    [Fact]
    public void Effective_expected_date_uses_latest_override_then_falls_back()
    {
        var receivable = NewReceivable(expectedDate: Today.AddDays(-10));
        var earlier = ReceivableDateOverride.Create(
            Tenant, Project, receivable.Id, receivable.ExpectedDate, Today.AddDays(2),
            "First extension", Actor, Now.AddHours(-2));
        var latest = ReceivableDateOverride.Create(
            Tenant, Project, receivable.Id, Today.AddDays(2), Today.AddDays(6),
            "Second extension", Actor, Now.AddHours(-1));

        Assert.Equal(Today.AddDays(6), CashScheduledAlertRules.EffectiveExpectedDate(receivable, [earlier, latest]));
        Assert.Equal(receivable.ExpectedDate, CashScheduledAlertRules.EffectiveExpectedDate(receivable, []));
        Assert.Equal(receivable.ExpectedDate, CashScheduledAlertRules.EffectiveExpectedDate(receivable, null));
    }

    [Fact]
    public void Overdue_receivable_boundary_respects_override_and_exclusions()
    {
        var overdue = NewReceivable(Today.AddDays(-1));
        var candidate = CashScheduledAlertRules.DetectReceivableOverdue(overdue, null, Today);
        Assert.NotNull(candidate);
        Assert.Equal(CashAlertTypes.ReceivableOverdue, candidate!.AlertType);
        Assert.Equal(Today, candidate.AlertDate);
        Assert.Equal(Today.AddDays(-1), candidate.ReferenceDate);
        Assert.Equal(-1, candidate.DaysDelta);
        Assert.Equal(1000m, candidate.Amount);

        // Due today is not overdue yet.
        Assert.Null(CashScheduledAlertRules.DetectReceivableOverdue(NewReceivable(Today), null, Today));

        // An override moved the effective date into the future.
        var extended = NewReceivable(Today.AddDays(-10));
        var futureOverride = ReceivableDateOverride.Create(
            Tenant, Project, extended.Id, extended.ExpectedDate, Today.AddDays(5),
            "Client extension", Actor, Now);
        Assert.Null(CashScheduledAlertRules.DetectReceivableOverdue(extended, [futureOverride], Today));

        // An override moved the effective date into the past.
        var delayed = NewReceivable(Today.AddDays(2));
        var pastOverride = ReceivableDateOverride.Create(
            Tenant, Project, delayed.Id, delayed.ExpectedDate, Today.AddDays(-2),
            "Revised earlier", Actor, Now);
        var delayedCandidate = CashScheduledAlertRules.DetectReceivableOverdue(delayed, [pastOverride], Today);
        Assert.NotNull(delayedCandidate);
        Assert.Equal(Today.AddDays(-2), delayedCandidate!.ReferenceDate);

        // Fully collected and written-off receivables are excluded.
        var collected = NewReceivable(Today.AddDays(-5));
        collected.MarkReceived(Today.AddDays(-4), 1000m, Actor, Clock);
        Assert.Null(CashScheduledAlertRules.DetectReceivableOverdue(collected, null, Today));

        // A partial collection still leaves an outstanding balance, so it still alerts.
        var partial = NewReceivable(Today.AddDays(-5));
        partial.RecordReceipt(Today.AddDays(-4), 400m, Actor, Clock);
        var partialCandidate = CashScheduledAlertRules.DetectReceivableOverdue(partial, null, Today);
        Assert.NotNull(partialCandidate);
        Assert.Equal(600m, partialCandidate!.Amount);

        var writtenOff = NewReceivable(Today.AddDays(-20));
        writtenOff.ApplyWriteOff(Today.AddDays(-1), 1000m, "Uncollectible", Actor, Now);
        Assert.Null(CashScheduledAlertRules.DetectReceivableOverdue(writtenOff, null, Today));
    }

    [Fact]
    public void Payable_due_window_includes_upcoming_boundary_and_overdue_and_excludes_closed()
    {
        const int window = 7;

        var dueInWindow = NewPayable(Today.AddDays(window));
        var boundary = CashScheduledAlertRules.DetectPayableDue(dueInWindow, Today, window);
        Assert.NotNull(boundary);
        Assert.Equal(CashAlertTypes.PayableDue, boundary!.AlertType);
        Assert.Equal(window, boundary.DaysDelta);

        Assert.Null(CashScheduledAlertRules.DetectPayableDue(NewPayable(Today.AddDays(window + 1)), Today, window));

        var dueToday = CashScheduledAlertRules.DetectPayableDue(NewPayable(Today), Today, window);
        Assert.NotNull(dueToday);
        Assert.Equal(0, dueToday!.DaysDelta);

        var overdue = CashScheduledAlertRules.DetectPayableDue(NewPayable(Today.AddDays(-3)), Today, window);
        Assert.NotNull(overdue);
        Assert.Equal(-3, overdue!.DaysDelta);

        var paid = NewPayable(Today.AddDays(-1));
        paid.MarkPaid(Today, 1000m, Actor, Clock);
        Assert.Null(CashScheduledAlertRules.DetectPayableDue(paid, Today, window));

        var disputed = NewPayable(Today.AddDays(-1));
        disputed.MarkDisputed("Price mismatch", Actor, Clock);
        Assert.Null(CashScheduledAlertRules.DetectPayableDue(disputed, Today, window));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CashScheduledAlertRules.DetectPayableDue(dueInWindow, Today, -1));
    }

    [Fact]
    public void Cheque_reminder_window_includes_maturity_boundary_and_overdue_and_excludes_closed()
    {
        const int window = 7;

        var pending = NewCheque(Today.AddDays(window));
        var boundary = CashScheduledAlertRules.DetectChequeDue(pending, Today, window);
        Assert.NotNull(boundary);
        Assert.Equal(CashAlertTypes.ChequeDue, boundary!.AlertType);
        Assert.Equal(window, boundary.DaysDelta);
        Assert.Equal("CHQ-100", boundary.Reference);
        Assert.Equal("Client A", boundary.SecondaryReference);

        Assert.Null(CashScheduledAlertRules.DetectChequeDue(NewCheque(Today.AddDays(window + 1)), Today, window));

        // A deposited cheque is still pending clearance, so it keeps alerting.
        var deposited = NewCheque(Today.AddDays(1));
        deposited.MarkDeposited(Today, null, Actor, Clock);
        Assert.NotNull(CashScheduledAlertRules.DetectChequeDue(deposited, Today, window));

        var overdue = CashScheduledAlertRules.DetectChequeDue(NewCheque(Today.AddDays(-2)), Today, window);
        Assert.NotNull(overdue);
        Assert.Equal(-2, overdue!.DaysDelta);

        var cleared = NewCheque(Today.AddDays(-1));
        cleared.MarkCleared(Today, null, Actor, Clock);
        Assert.Null(CashScheduledAlertRules.DetectChequeDue(cleared, Today, window));

        var bounced = NewCheque(Today.AddDays(-1));
        bounced.MarkBounced(Today, null, Actor, Clock);
        Assert.Null(CashScheduledAlertRules.DetectChequeDue(bounced, Today, window));

        var cancelled = NewCheque(Today.AddDays(-1));
        cancelled.Cancel(Today, null, Actor, Clock);
        Assert.Null(CashScheduledAlertRules.DetectChequeDue(cancelled, Today, window));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CashScheduledAlertRules.DetectChequeDue(pending, Today, -1));
    }

    [Fact]
    public void Dedupe_key_and_intent_id_are_deterministic_and_scoped()
    {
        var entityId = Guid.Parse("5c111111-1111-7111-8111-111111111111");
        var key = CashScheduledAlertRules.DedupeKey(CashAlertTypes.ReceivableOverdue, entityId, Today);

        Assert.Equal($"cash.receivable_overdue:{entityId:N}:2026-12-27", key);
        Assert.Equal(key, CashScheduledAlertRules.DedupeKey(CashAlertTypes.ReceivableOverdue, entityId, Today));
        Assert.NotEqual(key, CashScheduledAlertRules.DedupeKey(CashAlertTypes.PayableDue, entityId, Today));
        Assert.NotEqual(key, CashScheduledAlertRules.DedupeKey(CashAlertTypes.ReceivableOverdue, Guid.NewGuid(), Today));
        Assert.NotEqual(key, CashScheduledAlertRules.DedupeKey(CashAlertTypes.ReceivableOverdue, entityId, Today.AddDays(1)));

        var intentA1 = CashScheduledAlertRules.DeterministicIntentId(Tenant, key);
        var intentA2 = CashScheduledAlertRules.DeterministicIntentId(Tenant, key);
        var intentB = CashScheduledAlertRules.DeterministicIntentId(Guid.NewGuid(), key);
        Assert.Equal(intentA1, intentA2);
        Assert.NotEqual(intentA1, intentB);
    }

    private static Receivable NewReceivable(DateOnly expectedDate) =>
        Receivable.Create(
            Tenant, Project, "payment_certificate", Guid.NewGuid(), 1,
            expectedDate, 1000m, "EGP", 80, Actor, Clock);

    private static Payable NewPayable(DateOnly dueDate) =>
        Payable.Create(
            Tenant, Project, "supplier_invoice", Guid.NewGuid(), 1,
            dueDate, 1000m, "EGP", Actor, Clock);

    private static Cheque NewCheque(DateOnly dueDate) =>
        Cheque.Create(
            Tenant, Project, null, Cheque.DirectionIssued, "CHQ-100", "Bank A", "Client A",
            null, 1000m, "EGP", Today.AddDays(-30), dueDate, null, null, null, Actor, Clock);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
