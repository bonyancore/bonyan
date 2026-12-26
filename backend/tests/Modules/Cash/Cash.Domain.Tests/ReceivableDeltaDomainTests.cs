using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>CSH-207 domain rules for overrides, follow-ups and gated write-offs.</summary>
public sealed class ReceivableDeltaDomainTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly DateOnly Expected = new(2026, 12, 20);
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static Receivable BuildReceivable() =>
        Receivable.Create(
            TenantId, ProjectId, "payment_cert", Guid.NewGuid(), 1, Expected,
            1000m, "EGP", 80, ActorId, new FixedClock(Now));

    [Fact]
    public void OverrideExpectedDate_ChangesDateAndReturnsPreviousDate()
    {
        var receivable = BuildReceivable();
        var previous = receivable.OverrideExpectedDate(Expected.AddDays(5), ActorId, Now);

        Assert.Equal(Expected, previous);
        Assert.Equal(Expected.AddDays(5), receivable.ExpectedDate);
        Assert.Equal(1, receivable.RowVersion);
        Assert.Equal(Now, receivable.UpdatedAt);
    }

    [Fact]
    public void OverrideExpectedDate_RejectsUnchangedDate()
    {
        var receivable = BuildReceivable();
        Assert.Throws<DomainRuleViolation>(() =>
            receivable.OverrideExpectedDate(Expected, ActorId, Now));
    }

    [Fact]
    public void DateOverride_RequiresReasonAndPreservesDates()
    {
        Assert.Throws<DomainRuleViolation>(() => ReceivableDateOverride.Create(
            TenantId, ProjectId, Guid.NewGuid(), Expected, Expected.AddDays(1), " ", ActorId, Now));

        var entry = ReceivableDateOverride.Create(
            TenantId, ProjectId, Guid.NewGuid(), Expected, Expected.AddDays(1),
            "Client requested a delay", ActorId, Now);

        Assert.Equal(Expected, entry.OldExpectedDate);
        Assert.Equal(Expected.AddDays(1), entry.NewExpectedDate);
        Assert.Equal("Client requested a delay", entry.Reason);
        Assert.Equal(ActorId, entry.ActorId);
    }

    [Fact]
    public void FollowUp_CreateDefaultsToOpenAndUpdateAdvancesVersion()
    {
        var followUp = ReceivableFollowUp.Create(
            TenantId, ProjectId, Guid.NewGuid(), null, "Called the client",
            Expected.AddDays(-3), ActorId, Now);

        Assert.Equal(ReceivableFollowUpStatuses.Open, followUp.Status);
        Assert.Equal("Called the client", followUp.Notes);
        Assert.Equal(0, followUp.RowVersion);

        followUp.Update(
            ReceivableFollowUpStatuses.Promised, "Payment promised",
            Expected.AddDays(-1), clearNextFollowUpDate: false, ActorId, Now.AddDays(1));

        Assert.Equal(ReceivableFollowUpStatuses.Promised, followUp.Status);
        Assert.Equal("Payment promised", followUp.Notes);
        Assert.Equal(1, followUp.RowVersion);
    }

    [Fact]
    public void FollowUp_RejectsUnknownStatus()
    {
        Assert.Throws<DomainRuleViolation>(() => ReceivableFollowUp.Create(
            TenantId, ProjectId, Guid.NewGuid(), "unknown", null, null, ActorId, Now));
    }

    [Fact]
    public void WriteOff_CannotExecuteBeforeApproval()
    {
        var writeOff = ReceivableWriteOff.Create(
            TenantId, ProjectId, Guid.NewGuid(), 500m, "EGP", "Uncollectible", ActorId, Now);

        Assert.Equal(ReceivableWriteOffStatuses.Pending, writeOff.Status);
        var ex = Assert.Throws<DomainRuleViolation>(() => writeOff.MarkExecuted(ActorId, Now));
        Assert.Equal(CashErrorCodes.ReceivableWriteOffNotApproved, ex.Code);
    }

    [Fact]
    public void WriteOff_ApprovedRequestCanExecuteOnce()
    {
        var writeOff = ReceivableWriteOff.Create(
            TenantId, ProjectId, Guid.NewGuid(), 500m, "EGP", "Uncollectible", ActorId, Now);
        Assert.True(writeOff.ApplyApprovalOutcome(true, Guid.NewGuid(), "approved", Now));

        writeOff.MarkExecuted(ActorId, Now);
        Assert.Equal(ReceivableWriteOffStatuses.Executed, writeOff.Status);
        Assert.Equal(ActorId, writeOff.ExecutedBy);
        Assert.Throws<DomainRuleViolation>(() => writeOff.MarkExecuted(ActorId, Now));
    }

    [Fact]
    public void WriteOff_RejectedRequestCannotExecute()
    {
        var writeOff = ReceivableWriteOff.Create(
            TenantId, ProjectId, Guid.NewGuid(), 500m, "EGP", "Uncollectible", ActorId, Now);
        Assert.True(writeOff.ApplyApprovalOutcome(false, Guid.NewGuid(), "no", Now));

        var ex = Assert.Throws<DomainRuleViolation>(() => writeOff.MarkExecuted(ActorId, Now));
        Assert.Equal(CashErrorCodes.ReceivableWriteOffNotApproved, ex.Code);
    }

    [Fact]
    public void ApplyWriteOff_UpdatesReceivableAndRejectsSecondWriteOff()
    {
        var receivable = BuildReceivable();
        receivable.ApplyWriteOff(Expected, 300m, "Uncollectible", ActorId, Now);

        Assert.True(receivable.WrittenOff);
        Assert.Equal(300m, receivable.WrittenOffAmountBase);
        Assert.Throws<DomainRuleViolation>(() =>
            receivable.ApplyWriteOff(Expected, 100m, "Uncollectible", ActorId, Now));
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
