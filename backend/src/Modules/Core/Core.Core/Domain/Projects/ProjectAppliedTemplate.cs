using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Projects;

/// <summary>History of template applications on a project, one row per apply.</summary>
public sealed class ProjectAppliedTemplate : ITenantScopedEntity
{
    private ProjectAppliedTemplate() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid TemplateId { get; private set; }
    public DateTimeOffset AppliedAt { get; private set; }
    public Guid AppliedBy { get; private set; }
    public int CreatedWpCount { get; private set; }
    public int SkippedWpCount { get; private set; }

    public static ProjectAppliedTemplate Create(
        Guid id, TenantId tenantId, Guid projectId, Guid templateId,
        DateTimeOffset appliedAt, Guid appliedBy, int createdWpCount, int skippedWpCount)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || templateId == Guid.Empty || appliedBy == Guid.Empty)
            throw new ArgumentException("Ids cannot be empty.", nameof(id));
        ArgumentOutOfRangeException.ThrowIfNegative(createdWpCount);
        ArgumentOutOfRangeException.ThrowIfNegative(skippedWpCount);

        return new ProjectAppliedTemplate
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            TemplateId = templateId,
            AppliedAt = appliedAt,
            AppliedBy = appliedBy,
            CreatedWpCount = createdWpCount,
            SkippedWpCount = skippedWpCount
        };
    }
}
