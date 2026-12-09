using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Projects;

public static class SetupStepStatuses
{
    public const string NotStarted = "not_started";
    public const string InProgress = "in_progress";
    public const string Complete = "complete";
    public const string Skipped = "skipped";

    public static readonly IReadOnlyList<string> All = [NotStarted, InProgress, Complete, Skipped];
}

/// <summary>Progress of one step of the setup wizard for one project (Spec 02 §4.2.2).</summary>
public sealed class ProjectSetupStep : ITenantScopedEntity, IAuditableEntity
{
    /// <summary>Only these steps may be skipped; details, team and review are always required.</summary>
    public static readonly IReadOnlyList<string> SkippableSteps =
        [SetupSteps.Template, SetupSteps.BoqBudget, SetupSteps.Schedule];

    private ProjectSetupStep() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string StepKey { get; private set; } = default!;
    public string Status { get; private set; } = default!;
    public DateTimeOffset? CompletedAt { get; private set; }
    public Guid? CompletedBy { get; private set; }
    public string? SkipReason { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ProjectSetupStep Create(Guid id, TenantId tenantId, Guid projectId, string stepKey)
    {
        if (id == Guid.Empty || projectId == Guid.Empty)
            throw new ArgumentException("Ids cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (!SetupSteps.All.Contains(stepKey))
            throw new DomainRuleViolation("core.setup_step_invalid");

        return new ProjectSetupStep
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            StepKey = stepKey,
            Status = SetupStepStatuses.NotStarted
        };
    }

    public void MarkInProgress()
    {
        Status = SetupStepStatuses.InProgress;
        CompletedAt = null;
        CompletedBy = null;
        SkipReason = null;
    }

    public void Complete(Guid by, DateTimeOffset at)
    {
        if (by == Guid.Empty)
            throw new ArgumentException("Actor cannot be empty.", nameof(by));

        Status = SetupStepStatuses.Complete;
        CompletedAt = at;
        CompletedBy = by;
        SkipReason = null;
    }

    public void Skip(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required to skip a step.", nameof(reason));
        if (!SkippableSteps.Contains(StepKey))
            throw new DomainRuleViolation("core.setup_step_not_skippable");

        Status = SetupStepStatuses.Skipped;
        SkipReason = reason.Trim();
        CompletedAt = null;
        CompletedBy = null;
    }
}
