using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Zones;

/// <summary>
/// Project geographical zone aggregate (Spec 02 §4.3.1: core.zones).
/// Supports hierarchical site breakdown up to 5 levels (phase -> building -> floor -> area -> unit / external).
/// </summary>
public sealed class ProjectZone : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private ProjectZone() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid? ParentId { get; private set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string? NameEn { get; private set; }
    public ZoneType ZoneType { get; private set; }
    public int? LevelNo { get; private set; }
    public decimal? GrossAreaM2 { get; private set; }
    public string Path { get; private set; } = default!;  // materialized path, computed by service
    public int Depth { get; private set; }              // 1-5, computed by service
    public int SortOrder { get; private set; }
    public ZoneStatus Status { get; private set; }

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ProjectZone Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        string code,
        string nameAr,
        ZoneType zoneType,
        string path,
        int depth,
        int sortOrder,
        Guid? parentId = null,
        string? nameEn = null,
        int? levelNo = null,
        decimal? grossAreaM2 = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("ZoneId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (projectId == Guid.Empty)
            throw new ArgumentException("ProjectId cannot be empty.", nameof(projectId));
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Zone code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.zone_name_required");
        if (depth is < 1 or > 5)
            throw new DomainRuleViolation("core.zone_depth_exceeded");
        if (parentId == id)
            throw new DomainRuleViolation("core.zone_cycle");
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Zone path is required.", nameof(path));

        return new ProjectZone
        {
            Id          = id,
            TenantId    = tenantId,
            ProjectId   = projectId,
            ParentId    = parentId,
            Code        = code.Trim(),
            NameAr      = string.IsNullOrWhiteSpace(nameAr) ? string.Empty : nameAr.Trim(),
            NameEn      = string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim(),
            ZoneType    = zoneType,
            Path        = path,
            Depth       = depth,
            SortOrder   = sortOrder,
            LevelNo     = levelNo,
            GrossAreaM2 = grossAreaM2,
            Status      = ZoneStatus.Active
        };
    }

    public void Rename(string nameAr, string? nameEn = null)
    {
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.zone_name_required");

        NameAr = string.IsNullOrWhiteSpace(nameAr) ? string.Empty : nameAr.Trim();
        NameEn = string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim();
    }

    public void Archive()
    {
        if (Status == ZoneStatus.Archived)
            return;

        Status = ZoneStatus.Archived;
    }

    public void Reactivate()
    {
        Status = ZoneStatus.Active;
    }

    public void Move(Guid? parentId, string path, int depth, int sortOrder)
    {
        if (parentId == Id)
            throw new DomainRuleViolation("core.zone_cycle");
        if (depth is < 1 or > 5)
            throw new DomainRuleViolation("core.zone_depth_exceeded");
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Zone path is required.", nameof(path));

        ParentId  = parentId;
        Path      = path;
        Depth     = depth;
        SortOrder = sortOrder;
    }

    public void UpdateHierarchy(string path, int depth)
    {
        if (depth is < 1 or > 5)
            throw new DomainRuleViolation("core.zone_depth_exceeded");
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Zone path is required.", nameof(path));

        Path  = path;
        Depth = depth;
    }
}
