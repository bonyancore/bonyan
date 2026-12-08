using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Progress;

public sealed class WorkPackageStage : ITenantScopedEntity
{
    private WorkPackageStage() { }
    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public int StageNo { get; private set; }
    public string Name { get; private set; } = default!;
    public decimal WeightPct { get; private set; }

    public static WorkPackageStage Create(Guid id, TenantId tenantId, Guid projectId,
        Guid workPackageId, int stageNo, string name, decimal weightPct)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || workPackageId == Guid.Empty || stageNo < 1 ||
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200 || weightPct <= 0 ||
            weightPct > 100 || decimal.Round(weightPct, 4) != weightPct)
            throw new DomainRuleViolation("planning.stage_weights_invalid");
        return new WorkPackageStage { Id = id, TenantId = tenantId, ProjectId = projectId,
            WorkPackageId = workPackageId, StageNo = stageNo, Name = name.Trim(), WeightPct = weightPct };
    }
}
