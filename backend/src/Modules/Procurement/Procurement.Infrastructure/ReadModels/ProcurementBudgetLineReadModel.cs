using Construction.Cost.Contracts.Events;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Infrastructure.ReadModels;

/// <summary>The current approved Cost budget copied into Procurement for PO budget checks.</summary>
public sealed class ProcurementBudgetLineReadModel : ITenantScopedEntity
{
    private ProcurementBudgetLineReadModel() { }

    public TenantId TenantId { get; set; }
    public Guid BudgetId { get; private set; }
    public int BudgetVersion { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid CostCodeId { get; private set; }
    public decimal BudgetAmount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal? BudgetQuantity { get; private set; }
    public string? UnitCode { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ProcurementBudgetLineReadModel FromEvent(
        TenantId tenantId,
        Guid budgetId,
        Guid projectId,
        int version,
        string currency,
        DateTimeOffset updatedAt,
        BudgetLineV1 line) => new()
    {
        TenantId = tenantId,
        BudgetId = budgetId,
        BudgetVersion = version,
        ProjectId = projectId,
        WorkPackageId = line.WorkPackageId,
        CostCodeId = line.CostCodeId,
        BudgetAmount = line.TotalAmount,
        Currency = currency,
        BudgetQuantity = line.BudgetQty,
        UnitCode = line.UnitCode,
        UpdatedAt = updatedAt
    };
}
