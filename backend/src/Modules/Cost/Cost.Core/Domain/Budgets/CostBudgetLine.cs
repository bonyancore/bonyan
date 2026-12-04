using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Budgets;

/// <summary>
/// One budget line: a work package and a cost code with the five cost categories
/// (BR-CST-03). The line total is always the sum of the categories.
/// </summary>
public sealed class CostBudgetLine : ITenantScopedEntity
{
    private CostBudgetLine() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid BudgetId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid CostCodeId { get; private set; }
    public decimal Material { get; private set; }
    public decimal Labour { get; private set; }
    public decimal Subcontract { get; private set; }
    public decimal Equipment { get; private set; }
    public decimal Other { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal? BudgetQty { get; private set; }
    public decimal? BudgetUnitRate { get; private set; }
    public string? UnitCode { get; private set; }
    public BudgetReferenceStatus ReferenceStatus { get; private set; }

    public static CostBudgetLine Create(
        Guid id,
        TenantId tenantId,
        Guid budgetId,
        Guid workPackageId,
        Guid costCodeId,
        decimal material,
        decimal labour,
        decimal subcontract,
        decimal equipment,
        decimal other,
        decimal? budgetQty = null,
        decimal? budgetUnitRate = null,
        string? unitCode = null,
        BudgetReferenceStatus referenceStatus = BudgetReferenceStatus.Unverified)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Budget line id cannot be empty.", nameof(id));

        if (budgetId == Guid.Empty)
            throw new ArgumentException("Budget id cannot be empty.", nameof(budgetId));

        if (workPackageId == Guid.Empty)
            throw new DomainRuleViolation("cost.line_invalid");

        if (costCodeId == Guid.Empty)
            throw new DomainRuleViolation("cost.line_invalid");

        tenantId.EnsureValid();

        if (material < 0m || labour < 0m || subcontract < 0m || equipment < 0m || other < 0m)
            throw new DomainRuleViolation("cost.line_invalid");

        if (budgetQty is < 0m || budgetUnitRate is < 0m)
            throw new DomainRuleViolation("cost.line_invalid");

        var total = BudgetMath.Round4(material + labour + subcontract + equipment + other);

        if (budgetQty is { } qty && budgetUnitRate is { } rate
            && BudgetMath.Round4(qty * rate) > total)
        {
            throw new DomainRuleViolation("cost.line_invalid");
        }

        if ((budgetQty is null) != (budgetUnitRate is null))
            throw new DomainRuleViolation("cost.line_invalid");

        return new CostBudgetLine
        {
            Id = id,
            TenantId = tenantId,
            BudgetId = budgetId,
            WorkPackageId = workPackageId,
            CostCodeId = costCodeId,
            Material = BudgetMath.Round4(material),
            Labour = BudgetMath.Round4(labour),
            Subcontract = BudgetMath.Round4(subcontract),
            Equipment = BudgetMath.Round4(equipment),
            Other = BudgetMath.Round4(other),
            TotalAmount = total,
            BudgetQty = budgetQty is { } q ? BudgetMath.Round4(q) : null,
            BudgetUnitRate = budgetUnitRate is { } r ? BudgetMath.Round4(r) : null,
            UnitCode = string.IsNullOrWhiteSpace(unitCode) ? null : unitCode.Trim().ToLowerInvariant(),
            ReferenceStatus = referenceStatus
        };
    }

    /// <summary>Marks the references verified once the Core catalogue confirms them.</summary>
    public void MarkVerified() => ReferenceStatus = BudgetReferenceStatus.Verified;

    /// <summary>
    /// The line as it stood at approval, for the integration event. An approved budget is frozen,
    /// so the snapshot and the stored row cannot disagree.
    /// </summary>
    public BudgetLineSnapshot ToSnapshot() => new(
        WorkPackageId,
        CostCodeId,
        Material,
        Labour,
        Subcontract,
        Equipment,
        Other,
        TotalAmount,
        BudgetQty,
        UnitCode);

    public bool HasAmount => TotalAmount > 0m;
}

/// <summary>Budget money rules: four decimal places, rounded once, away from zero.</summary>
public static class BudgetMath
{
    public static decimal Round4(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
