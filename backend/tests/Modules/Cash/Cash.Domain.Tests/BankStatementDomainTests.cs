using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Xunit;

namespace Construction.Cash.Domain.Tests;

/// <summary>CSH-212 domain rules for reconciliation and statement line matching.</summary>
public sealed class BankStatementDomainTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly StatementDate = new(2026, 12, 15);

    [Fact]
    public void Create_MarksBalancedStatementReconciled()
    {
        var statement = BankStatement.Create(
            TenantId, AccountId, "EGP", StatementDate, 1000m, 1625m, 625m,
            3, ActorId, Now);

        Assert.Equal(1625m, statement.ComputedClosingBalance);
        Assert.Equal(0m, statement.Variance);
        Assert.True(statement.IsReconciled);
        Assert.Equal(3, statement.LineCount);
    }

    [Fact]
    public void Recalculate_SurfacesExactVariance()
    {
        var statement = BankStatement.Create(
            TenantId, AccountId, "EGP", StatementDate, 1000m, 1700m, 625m,
            3, ActorId, Now);

        Assert.Equal(1625m, statement.ComputedClosingBalance);
        Assert.Equal(75m, statement.Variance);
        Assert.False(statement.IsReconciled);
    }

    [Fact]
    public void ManualMatch_RequiresExactlyOneTarget()
    {
        var line = BankStatementLine.Create(
            TenantId, Guid.NewGuid(), 1, StatementDate, "Transfer", null, -500m);

        Assert.Throws<DomainRuleViolation>(() =>
            line.ManualMatch(null, null, ActorId, Now));
        Assert.Throws<DomainRuleViolation>(() =>
            line.ManualMatch(Guid.NewGuid(), Guid.NewGuid(), ActorId, Now));
    }

    [Fact]
    public void AutoMatch_RespectsOutflowAndInflowDirection()
    {
        var outgoing = BankStatementLine.Create(
            TenantId, Guid.NewGuid(), 1, StatementDate, "Supplier payment", null, -500m);
        var incoming = BankStatementLine.Create(
            TenantId, Guid.NewGuid(), 2, StatementDate, "Client receipt", null, 1200m);

        outgoing.AutoMatchPayable(Guid.NewGuid(), ActorId, Now);
        incoming.AutoMatchReceivable(Guid.NewGuid(), ActorId, Now);

        Assert.True(outgoing.IsMatched);
        Assert.Equal(BankStatementMatchTypes.Auto, outgoing.MatchType);
        Assert.True(incoming.IsMatched);
    }

    [Fact]
    public void ManualMatch_ThenSecondMatchIsRejected()
    {
        var line = BankStatementLine.Create(
            TenantId, Guid.NewGuid(), 1, StatementDate, "Supplier payment", null, -500m);
        var payableId = Guid.NewGuid();

        line.ManualMatch(payableId, null, ActorId, Now);
        Assert.Equal(payableId, line.MatchedPayableId);
        Assert.Equal(BankStatementMatchTypes.Manual, line.MatchType);

        Assert.Throws<DomainRuleViolation>(() =>
            line.ManualMatch(payableId, null, ActorId, Now));
    }

    [Fact]
    public void Create_RejectsZeroAmount()
    {
        Assert.Throws<DomainRuleViolation>(() => BankStatementLine.Create(
            TenantId, Guid.NewGuid(), 1, StatementDate, "Zero", null, 0m));
    }
}
