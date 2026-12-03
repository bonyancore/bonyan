using Construction.Cost.Core.Domain.Budgets;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Cost.Domain.Tests.Budgets;

/// <summary>
/// U01–U07 of the CST-201 plan: the budget invariants (BR-CST-01…05), the state machine,
/// the version chain, the frozen approved state, money precision, the reference gate and the
/// domain events. No database, no clock, no IO.
/// </summary>
public sealed class CostBudgetTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid Project = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private const string Currency = "EGP";

    // ---------- U01: the invariants of BR-CST-03 ----------

    [Fact]
    public void U01_Line_RejectsNegativeCategory()
    {
        var budget = NewDraft();

        var error = Assert.Throws<DomainRuleViolation>(() => Line(budget, material: -0.0001m));

        Assert.Equal("cost.line_invalid", error.Code);
    }

    [Fact]
    public void U01_Line_TotalIsTheSumOfTheFiveCategories()
    {
        var budget = NewDraft();

        var line = Line(budget, material: 100.1111m, labour: 200.2222m, subcontract: 300m,
            equipment: 400m, other: 500m);

        Assert.Equal(1500.3333m, line.TotalAmount);
    }

    [Fact]
    public void U01_Line_RejectsQuantityTimesRateAboveTheLineTotal()
    {
        var budget = NewDraft();

        var error = Assert.Throws<DomainRuleViolation>(
            () => Line(budget, material: 100m, qty: 10m, rate: 11m));

        Assert.Equal("cost.line_invalid", error.Code);
    }

    [Fact]
    public void U01_Line_AllowsQuantityTimesRateEqualToTheLineTotal()
    {
        var budget = NewDraft();

        var line = Line(budget, material: 100m, qty: 10m, rate: 10m);

        Assert.Equal(100m, line.TotalAmount);
    }

    [Fact]
    public void U01_Line_RejectsMissingWorkPackageOrCostCode()
    {
        var budget = NewDraft();

        Assert.Equal("cost.line_invalid",
            Assert.Throws<DomainRuleViolation>(() => Line(budget, workPackageId: Guid.Empty)).Code);
        Assert.Equal("cost.line_invalid",
            Assert.Throws<DomainRuleViolation>(() => Line(budget, costCodeId: Guid.Empty)).Code);
    }

    [Fact]
    public void U01_Line_RejectsQuantityWithoutRate()
    {
        var budget = NewDraft();

        var error = Assert.Throws<DomainRuleViolation>(
            () => CostBudgetLine.Create(Guid.NewGuid(), Tenant, budget.Id, Guid.NewGuid(), Guid.NewGuid(),
                10m, 0m, 0m, 0m, 0m, budgetQty: 5m));

        Assert.Equal("cost.line_invalid", error.Code);
    }

    [Fact]
    public void U01_Budget_RejectsADuplicateWorkPackageAndCostCode()
    {
        var budget = NewDraft();
        var workPackage = Guid.NewGuid();
        var costCode = Guid.NewGuid();

        var error = Assert.Throws<DomainRuleViolation>(() => budget.ReplaceLines(
        [
            Line(budget, workPackageId: workPackage, costCodeId: costCode),
            Line(budget, workPackageId: workPackage, costCodeId: costCode, material: 5m)
        ]));

        Assert.Equal("cost.line_duplicate", error.Code);
    }

    [Fact]
    public void U01_Budget_RejectsMoreThanFiveThousandLines()
    {
        var budget = NewDraft();
        var lines = Enumerable.Range(0, CostBudget.MaxLines + 1)
            .Select(_ => Line(budget))
            .ToList();

        var error = Assert.Throws<DomainRuleViolation>(() => budget.ReplaceLines(lines));

        Assert.Equal("cost.budget_too_many_lines", error.Code);
    }

    [Fact]
    public void U01_Budget_TotalAlwaysEqualsTheSumOfItsLines()
    {
        // Property test with a deterministic generator (no Random, so the run is reproducible).
        for (var round = 0; round < 50; round++)
        {
            var budget = NewDraft();
            var lines = new List<CostBudgetLine>();
            var expected = 0m;

            for (var i = 0; i < 1 + (round % 7); i++)
            {
                var material = Cents(round * 31 + i * 7);
                var labour = Cents(round * 17 + i * 3);
                var line = Line(budget, material: material, labour: labour);
                lines.Add(line);
                expected += line.TotalAmount;
            }

            budget.ReplaceLines(lines);

            Assert.Equal(BudgetMath.Round4(expected), budget.TotalAmount);
            Assert.Equal(budget.Lines.Sum(line => line.TotalAmount), budget.TotalAmount);
        }

        static decimal Cents(int seed) => seed % 1000 + 0.1234m;
    }

    [Fact]
    public void U01_Budget_RejectsALineBelongingToAnotherBudget()
    {
        var budget = NewDraft();
        var foreign = NewDraft();

        var error = Assert.Throws<DomainRuleViolation>(() => budget.ReplaceLines([Line(foreign)]));

        Assert.Equal("cost.line_invalid", error.Code);
    }

    // ---------- U02: the transition table ----------

    [Fact]
    public void U02_Draft_CanBeSubmitted()
    {
        var budget = SubmittedBudget();

        Assert.Equal(BudgetStatus.Submitted, budget.Status);
        Assert.False(budget.IsCurrent);
    }

    [Fact]
    public void U02_EveryIllegalTransitionIsRejected()
    {
        var draft = NewDraft();

        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => draft.MarkApproved(null, DateTimeOffset.UnixEpoch)).Code);
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => draft.MarkRejected("no", DateTimeOffset.UnixEpoch)).Code);
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => draft.MarkSuperseded()).Code);

        var submitted = SubmittedBudget();
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => submitted.Submit()).Code);

        var approved = ApprovedBudget();
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => approved.Cancel()).Code);
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => approved.MarkApproved(null, DateTimeOffset.UnixEpoch)).Code);

        var rejected = SubmittedBudget();
        rejected.MarkRejected("too high", DateTimeOffset.UnixEpoch);
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => rejected.MarkApproved(null, DateTimeOffset.UnixEpoch)).Code);
    }

    [Fact]
    public void U02_Submitted_CanBeCancelled_AndCancelledIsTerminal()
    {
        var budget = SubmittedBudget();

        budget.Cancel();

        Assert.Equal(BudgetStatus.Cancelled, budget.Status);
        Assert.Equal("cost.invalid_state_transition",
            Assert.Throws<DomainRuleViolation>(() => budget.MarkApproved(null, DateTimeOffset.UnixEpoch)).Code);
    }

    [Fact]
    public void U02_Submit_RequiresAtLeastOneLineWithAnAmount()
    {
        var empty = NewDraft();
        Assert.Equal("cost.budget_incomplete",
            Assert.Throws<DomainRuleViolation>(() => empty.Submit()).Code);

        var zero = NewDraft();
        zero.ReplaceLines([Line(zero, material: 0m)]);
        Assert.Equal("cost.budget_incomplete",
            Assert.Throws<DomainRuleViolation>(() => zero.Submit()).Code);
    }

    // ---------- U03: the version chain ----------

    [Fact]
    public void U03_SecondVersion_RequiresAReasonAndAPredecessor()
    {
        var withoutReason = Assert.Throws<DomainRuleViolation>(
            () => CostBudget.CreateDraft(Guid.NewGuid(), Tenant, Project, Currency, version: 2,
                supersedesId: Guid.NewGuid()));

        Assert.Equal("cost.reason_required", withoutReason.Code);

        var withoutPredecessor = Assert.Throws<DomainRuleViolation>(
            () => CostBudget.CreateDraft(Guid.NewGuid(), Tenant, Project, Currency, version: 2,
                changeReason: "scope change"));

        Assert.Equal("cost.reason_required", withoutPredecessor.Code);
    }

    [Fact]
    public void U03_SecondVersion_KeepsTheChain()
    {
        var first = Guid.NewGuid();

        var second = CostBudget.CreateDraft(Guid.NewGuid(), Tenant, Project, Currency, version: 2,
            supersedesId: first, changeReason: "  client change order 12  ");

        Assert.Equal(2, second.Version);
        Assert.Equal(first, second.SupersedesId);
        Assert.Equal("client change order 12", second.ChangeReason);
    }

    [Fact]
    public void U03_FirstVersion_CannotSupersedeAnything()
    {
        var error = Assert.Throws<DomainRuleViolation>(
            () => CostBudget.CreateDraft(Guid.NewGuid(), Tenant, Project, Currency,
                supersedesId: Guid.NewGuid()));

        Assert.Equal("cost.invalid_state_transition", error.Code);
    }

    // ---------- U04: an approved version is frozen ----------

    [Fact]
    public void U04_ApprovedBudget_RejectsLineChanges()
    {
        var approved = ApprovedBudget();

        var error = Assert.Throws<DomainRuleViolation>(() => approved.ReplaceLines([]));

        Assert.Equal("cost.budget_not_editable", error.Code);
    }

    [Fact]
    public void U04_SubmittedBudget_RejectsLineChanges()
    {
        var submitted = SubmittedBudget();

        var error = Assert.Throws<DomainRuleViolation>(
            () => submitted.ReplaceLines([Line(submitted, material: 1m)]));

        Assert.Equal("cost.budget_not_editable", error.Code);
    }

    [Fact]
    public void U04_SupersedingAnApprovedVersion_ClearsIsCurrent()
    {
        var approved = ApprovedBudget();
        Assert.True(approved.IsCurrent);

        approved.MarkSuperseded();

        Assert.Equal(BudgetStatus.Superseded, approved.Status);
        Assert.False(approved.IsCurrent);
    }

    // ---------- U05: money precision ----------

    [Fact]
    public void U05_Money_RoundsHalfAwayFromZeroAtFourDecimals()
    {
        Assert.Equal(0.0001m, BudgetMath.Round4(0.00005m));
        Assert.Equal(-0.0001m, BudgetMath.Round4(-0.00005m));
        Assert.Equal(1.2346m, BudgetMath.Round4(1.23455m));
    }

    [Fact]
    public void U05_BudgetTotal_IsRoundedOnceAfterSumming()
    {
        var budget = NewDraft();

        budget.ReplaceLines(
        [
            Line(budget, material: 0.00005m),
            Line(budget, material: 0.00005m),
            Line(budget, material: 0.00005m)
        ]);

        // Each line rounds to 0.0001; three of them sum to 0.0003 (no double rounding of the sum).
        Assert.Equal(0.0003m, budget.TotalAmount);
    }

    [Fact]
    public void U05_Line_StoresFourDecimalPlaces()
    {
        var budget = NewDraft();

        var line = Line(budget, material: 10.12345m);

        Assert.Equal(10.1235m, line.Material);
        Assert.Equal(10.1235m, line.TotalAmount);
    }

    // ---------- U06: the reference gate ----------

    [Fact]
    public void U06_UnverifiedReferences_BlockSubmission()
    {
        var budget = NewDraft();
        budget.ReplaceLines([Line(budget)]);

        var error = Assert.Throws<DomainRuleViolation>(() => budget.Submit());

        Assert.Equal("cost.reference_catalog_unavailable", error.Code);
        Assert.Equal(BudgetStatus.Draft, budget.Status);
    }

    [Fact]
    public void U06_UnverifiedReferences_MaySubmitWhenTheGateIsOff()
    {
        var budget = NewDraft();
        budget.ReplaceLines([Line(budget)]);

        budget.Submit(allowUnverifiedReferences: true);

        Assert.Equal(BudgetStatus.Submitted, budget.Status);
    }

    [Fact]
    public void U06_VerifiedReferences_SubmitNormally()
    {
        var budget = NewDraft();
        var line = Line(budget);
        line.MarkVerified();
        budget.ReplaceLines([line]);

        budget.Submit();

        Assert.Equal(BudgetStatus.Submitted, budget.Status);
        Assert.Equal(BudgetReferenceStatus.Verified, budget.Lines[0].ReferenceStatus);
    }

    // ---------- U07: the domain events ----------

    [Fact]
    public void U07_FirstApproval_RaisesBudgetApprovedOnce()
    {
        var budget = SubmittedBudget();

        budget.MarkApproved(Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        var raised = Assert.Single(budget.DomainEvents);
        var approved = Assert.IsType<BudgetApproved>(raised);
        Assert.Equal(budget.Id, approved.BudgetId);
        Assert.Equal(1, approved.Version);
        Assert.Equal(budget.TotalAmount, approved.TotalAmount);
        Assert.Equal(Currency, approved.Currency);

        budget.ClearDomainEvents();
        Assert.Empty(budget.DomainEvents);
    }

    [Fact]
    public void U07_LaterApproval_RaisesBudgetRevisedWithThePreviousVersion()
    {
        var first = Guid.NewGuid();
        var budget = CostBudget.CreateDraft(Guid.NewGuid(), Tenant, Project, Currency, version: 2,
            supersedesId: first, changeReason: "client change order 12");
        budget.ReplaceLines([Line(budget, material: 50m)]);
        budget.Submit(allowUnverifiedReferences: true);

        budget.MarkApproved(Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        var revised = Assert.IsType<BudgetRevised>(Assert.Single(budget.DomainEvents));
        Assert.Equal(2, revised.Version);
        Assert.Equal(1, revised.PreviousVersion);
        Assert.Equal("client change order 12", revised.ChangeReason);
    }

    [Fact]
    public void U07_RepeatedApproval_RaisesNothingNew()
    {
        var budget = SubmittedBudget();
        budget.MarkApproved(Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        budget.ClearDomainEvents();

        Assert.Throws<DomainRuleViolation>(
            () => budget.MarkApproved(Guid.NewGuid(), DateTimeOffset.UnixEpoch));

        Assert.Empty(budget.DomainEvents);
    }

    // ---------- helpers ----------

    private static CostBudget NewDraft() =>
        CostBudget.CreateDraft(Guid.NewGuid(), Tenant, Project, Currency);

    private static CostBudget SubmittedBudget()
    {
        var budget = NewDraft();
        budget.ReplaceLines([Line(budget, material: 100m)]);
        budget.Submit(allowUnverifiedReferences: true);
        return budget;
    }

    private static CostBudget ApprovedBudget()
    {
        var budget = SubmittedBudget();
        budget.MarkApproved(Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        return budget;
    }

    private static CostBudgetLine Line(
        CostBudget budget,
        decimal material = 10m,
        decimal labour = 0m,
        decimal subcontract = 0m,
        decimal equipment = 0m,
        decimal other = 0m,
        decimal? qty = null,
        decimal? rate = null,
        Guid? workPackageId = null,
        Guid? costCodeId = null) =>
        CostBudgetLine.Create(
            Guid.NewGuid(),
            budget.TenantId,
            budget.Id,
            workPackageId ?? Guid.NewGuid(),
            costCodeId ?? Guid.NewGuid(),
            material,
            labour,
            subcontract,
            equipment,
            other,
            qty,
            rate);
}
