using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Budgets;

public sealed class CostBudgetTransfer : ITenantScopedEntity, IAuditableEntity
{
    private readonly List<CostBudgetTransferLine> _lines = [];

    private CostBudgetTransfer() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid BudgetId { get; private set; }
    public string Reason { get; private set; } = default!;

    public IReadOnlyList<CostBudgetTransferLine> Lines => _lines;

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static CostBudgetTransfer Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        Guid budgetId,
        string reason,
        Guid createdBy,
        DateTimeOffset createdAt,
        IEnumerable<CostBudgetTransferLine> lines)
    {
        if (id == Guid.Empty) throw new ArgumentException("Transfer id cannot be empty.", nameof(id));
        if (projectId == Guid.Empty) throw new DomainRuleViolation("cost.line_invalid");
        if (budgetId == Guid.Empty) throw new DomainRuleViolation("cost.line_invalid");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainRuleViolation("cost.budget_transfer_reason_required");
        tenantId.EnsureValid();

        var materialized = lines?.ToList() ?? [];
        if (materialized.Count < 2) throw new DomainRuleViolation("cost.transfer_unbalanced");

        var sum = materialized.Sum(l => l.DeltaAmount);
        if (sum != 0m) throw new DomainRuleViolation("cost.transfer_unbalanced");

        if (materialized.Any(l => l.DeltaAmount == 0m)) throw new DomainRuleViolation("cost.transfer_invalid_amount");

        if (materialized.Select(l => l.BudgetLineId).Distinct().Count() != materialized.Count)
        {
            throw new DomainRuleViolation("cost.budget_transfer_duplicate_line");
        }

        return new CostBudgetTransfer
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            BudgetId = budgetId,
            Reason = reason.Trim(),
            CreatedAt = createdAt.UtcDateTime,
            CreatedBy = createdBy,
            UpdatedAt = createdAt.UtcDateTime,
            UpdatedBy = createdBy
        };
    }

    public void AddLines(IEnumerable<CostBudgetTransferLine> lines)
    {
        _lines.AddRange(lines);
    }
}

public sealed class CostBudgetTransferLine
{
    private CostBudgetTransferLine() { }

    public Guid Id { get; private set; }
    public Guid TransferId { get; private set; }
    public Guid BudgetLineId { get; private set; }
    public decimal DeltaAmount { get; private set; }

    public static CostBudgetTransferLine Create(Guid id, Guid transferId, Guid budgetLineId, decimal deltaAmount)
    {
        if (id == Guid.Empty) throw new ArgumentException("Line id cannot be empty.", nameof(id));
        if (transferId == Guid.Empty) throw new ArgumentException("Transfer id cannot be empty.", nameof(transferId));
        if (budgetLineId == Guid.Empty) throw new DomainRuleViolation("cost.line_invalid");
        return new CostBudgetTransferLine
        {
            Id = id,
            TransferId = transferId,
            BudgetLineId = budgetLineId,
            DeltaAmount = BudgetMath.Round4(deltaAmount)
        };
    }
}
