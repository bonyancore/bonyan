using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.WorkPackages;

/// <summary>A cost code a work package may be charged to (Spec 02 BR-COR-21).</summary>
public sealed class WorkPackageCostCode : ITenantScopedEntity
{
    private WorkPackageCostCode() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid WorkPackageId { get; private set; }
    public Guid CostCodeId { get; private set; }
    public bool IsDefault { get; private set; }

    public static WorkPackageCostCode Create(Guid id, TenantId tenantId, Guid workPackageId, Guid costCodeId, bool isDefault = false)
    {
        if (id == Guid.Empty || workPackageId == Guid.Empty || costCodeId == Guid.Empty)
            throw new ArgumentException("Ids cannot be empty.", nameof(id));
        tenantId.EnsureValid();

        return new WorkPackageCostCode
        {
            Id = id,
            TenantId = tenantId,
            WorkPackageId = workPackageId,
            CostCodeId = costCodeId,
            IsDefault = isDefault
        };
    }
}
