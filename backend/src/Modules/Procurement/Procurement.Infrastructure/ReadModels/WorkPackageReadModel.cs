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

    public void Apply(WorkPackageUpdatedV1 payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.WorkPackageId == Guid.Empty)
            throw new InvalidOperationException("A Core work-package update must include its work package id.");

        if (payload.ProjectId != Guid.Empty)
            ProjectId = payload.ProjectId;
        if (!string.IsNullOrWhiteSpace(payload.Status))
            Status = payload.Status;
        if (!string.IsNullOrWhiteSpace(payload.NameAr))
            NameAr = payload.NameAr;
    }

    public void Apply(WorkPackageArchivedV1 payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.WorkPackageId == Guid.Empty)
            throw new InvalidOperationException("A Core work-package archive event must include its work package id.");

        if (!string.IsNullOrWhiteSpace(payload.Code))
            Code = payload.Code;
        Status = "archived";
    }
}
