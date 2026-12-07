using Construction.Core.Contracts.Events;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Infrastructure.ReadModels;

/// <summary>Tenant-scoped Core work-package data used by Procurement handlers.</summary>
public sealed class WorkPackageReadModel : ITenantScopedEntity
{
    private WorkPackageReadModel() { }

    public TenantId TenantId { get; set; }
    public Guid WorkPackageId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid TradeId { get; private set; }
    public Guid? ZoneId { get; private set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string Status { get; private set; } = default!;
    public string ProgressMethod { get; private set; } = default!;
    public bool IsTimeRelated { get; private set; }

    public static WorkPackageReadModel FromCreatedEvent(TenantId tenantId, WorkPackageCreatedV1 payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var model = new WorkPackageReadModel { TenantId = tenantId };
        model.Apply(payload);
        return model;
    }

    public void Apply(WorkPackageCreatedV1 payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.WorkPackageId == Guid.Empty || payload.ProjectId == Guid.Empty || payload.TradeId == Guid.Empty)
            throw new InvalidOperationException("A Core work-package event must include its work package, project, and trade ids.");

        WorkPackageId = payload.WorkPackageId;
        ProjectId = payload.ProjectId;
        TradeId = payload.TradeId;
        ZoneId = payload.ZoneId;
        Code = payload.Code;
        NameAr = payload.NameAr;
        Status = payload.Status;
        ProgressMethod = payload.ProgressMethod;
        IsTimeRelated = payload.IsTimeRelated;
    }
}
