using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>PRC-411: Cash payable reactions to procurement payment events.</summary>
public sealed class PayablePaymentEventTests
{
    private static readonly IClock Clock = new SystemClock();
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();

    private static Payable Build() => Payable.Create(
        TenantId, ProjectId, "supplier_invoice", Guid.NewGuid(), 1,
        DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
        50_000m, "EGP", ActorId, Clock);

    [Fact]
    public void ApplyPaymentScheduled_SetsPlannedDateAndStatus()
    {
        var payable = Build();
        var scheduledDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));

        var changed = payable.ApplyPaymentScheduled(scheduledDate, ActorId, Clock);

        Assert.True(changed);
        Assert.Equal("scheduled", payable.Status);
        Assert.Equal(scheduledDate, payable.PlannedPayDate);
    }

    [Fact]
    public void ApplyPaymentExecuted_MarksPayablePaid()
    {
        var payable = Build();
        var executedDate = DateOnly.FromDateTime(DateTime.UtcNow);

        var changed = payable.ApplyPaymentExecuted(executedDate, 50_000m, ActorId, Clock);

        Assert.True(changed);
        Assert.True(payable.Paid);
        Assert.Equal(executedDate, payable.PaidDate);
        Assert.Equal(50_000m, payable.PaidAmountBase);
        Assert.Equal("paid", payable.Status);
    }

    [Fact]
    public void ReversePaymentExecution_ReopensPaidPayable()
    {
        var payable = Build();
        payable.ApplyPaymentExecuted(DateOnly.FromDateTime(DateTime.UtcNow), 50_000m, ActorId, Clock);

        var changed = payable.ReversePaymentExecution(ActorId, Clock);

        Assert.True(changed);
        Assert.False(payable.Paid);
        Assert.Null(payable.PaidDate);
        Assert.Equal("matched", payable.Status);
    }

    [Fact]
    public void ApplyPaymentScheduled_DisputedPayable_IsIgnored()
    {
        var payable = Build();
        payable.MarkDisputed("price mismatch", ActorId, Clock);

        var changed = payable.ApplyPaymentScheduled(DateOnly.FromDateTime(DateTime.UtcNow), ActorId, Clock);

        Assert.False(changed);
        Assert.Equal("disputed", payable.Status);
    }
}
