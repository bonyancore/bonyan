using Construction.Cost.Core.Domain.Budgets;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Cost.Domain.Tests.Budgets;

public sealed class CostBudgetTransferTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid Project = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Budget = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Line = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static CostBudgetTransferLine L(decimal delta, Guid? lineId = null) =>
        CostBudgetTransferLine.Create(Guid.NewGuid(), Guid.NewGuid(), lineId ?? Line, delta);

    [Fact]
    public void Transfer_RequiresReason()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            CostBudgetTransfer.Create(Guid.NewGuid(), Tenant, Project, Budget, "  ", Guid.NewGuid(),
                DateTimeOffset.UtcNow, [L(10m), L(-10m)]));
        Assert.Equal("cost.budget_transfer_reason_required", ex.Code);
    }

    [Fact]
    public void Transfer_RejectsUnbalanced()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            CostBudgetTransfer.Create(Guid.NewGuid(), Tenant, Project, Budget, "r", Guid.NewGuid(),
                DateTimeOffset.UtcNow, [L(10m), L(-5m)]));
        Assert.Equal("cost.transfer_unbalanced", ex.Code);
    }

    [Fact]
    public void Transfer_RejectsZeroDelta()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            CostBudgetTransfer.Create(Guid.NewGuid(), Tenant, Project, Budget, "r", Guid.NewGuid(),
                DateTimeOffset.UtcNow, [L(0m), L(0m)]));
        Assert.Equal("cost.transfer_invalid_amount", ex.Code);
    }

    [Fact]
    public void Transfer_RejectsDuplicateBudgetLine()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            CostBudgetTransfer.Create(Guid.NewGuid(), Tenant, Project, Budget, "r", Guid.NewGuid(),
                DateTimeOffset.UtcNow, [L(10m), L(-10m)]));
        Assert.Equal("cost.budget_transfer_duplicate_line", ex.Code);
    }

    [Fact]
    public void Transfer_AcceptsZeroSum()
    {
        var lines = new[] { L(10m, Guid.NewGuid()), L(-10m, Guid.NewGuid()) };
        var t = CostBudgetTransfer.Create(Guid.NewGuid(), Tenant, Project, Budget, "r", Guid.NewGuid(),
            DateTimeOffset.UtcNow, lines);
        t.AddLines(lines);
        Assert.Equal(2, t.Lines.Count);
    }
}
