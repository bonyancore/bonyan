using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Closeout.Core.Domain;

public sealed class PunchItem : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private PunchItem() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string PunchNo { get; private set; } = string.Empty;
    public Guid ProjectId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string Severity { get; private set; } = "medium";
    public bool IsCritical { get; private set; }
    public string Phase { get; private set; } = "pre_handover";
    public string Status { get; private set; } = "open";
    public string? ClosureKind { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public static PunchItem Raise(
        Guid id,
        TenantId tenantId,
        string punchNo,
        Guid projectId,
        Guid? workPackageId,
        string title,
        string? description,
        string severity,
        bool isCritical,
        string phase,
        Guid actorId)
    {
        return new PunchItem
        {
            Id = id,
            TenantId = tenantId,
            PunchNo = punchNo,
            ProjectId = projectId,
            WorkPackageId = workPackageId,
            Title = title,
            Description = description,
            Severity = severity,
            IsCritical = isCritical,
            Phase = phase,
            Status = "open",
            CreatedBy = actorId,
            UpdatedBy = actorId
        };
    }

    public void Close(string closureKind, Guid actorId)
    {
        Status = "closed";
        ClosureKind = closureKind;
        ClosedAt = DateTimeOffset.UtcNow;
        ClosedBy = actorId;
        UpdatedBy = actorId;
    }
}
