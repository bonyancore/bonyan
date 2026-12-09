using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Domain.Entitlements;

public enum DowngradeReviewStatus
{
    PendingConfirmation,
    UsageVerificationUnavailable,
    ExceedsUsage,
    Applied,
    Expired
}

/// <summary>
/// Persisted Phase-1 review record for two-phase tenant plan downgrades (Spec 17 §6 BR-CTL-09, PLT-111).
/// </summary>
public sealed class PlanDowngradeReview
{
    private PlanDowngradeReview() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string CurrentPlanCode { get; private set; } = default!;
    public string TargetPlanCode { get; private set; } = default!;
    public DowngradeReviewStatus Status { get; private set; }
    public string Reason { get; private set; } = default!;
    public Guid RequestedByOperatorId { get; private set; }
    public Guid? ConfirmedByOperatorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AppliedAt { get; private set; }

    public static PlanDowngradeReview Create(
        Guid id,
        Guid tenantId,
        string currentPlanCode,
        string targetPlanCode,
        DowngradeReviewStatus status,
        string reason,
        Guid requestedByOperatorId,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (id == Guid.Empty || tenantId == Guid.Empty || requestedByOperatorId == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Invalid downgrade review identifiers.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.SensitiveReasonRequired, "A reason is required for plan changes.");
        }

        return new PlanDowngradeReview
        {
            Id = id,
            TenantId = tenantId,
            CurrentPlanCode = currentPlanCode.Trim().ToLowerInvariant(),
            TargetPlanCode = targetPlanCode.Trim().ToLowerInvariant(),
            Status = status,
            Reason = reason.Trim(),
            RequestedByOperatorId = requestedByOperatorId,
            CreatedAt = createdAt,
            ExpiresAt = expiresAt
        };
    }

    public void MarkApplied(Guid confirmedByOperatorId, DateTimeOffset appliedAt)
    {
        if (Status != DowngradeReviewStatus.PendingConfirmation)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.DowngradeReviewInvalidState,
                $"Cannot confirm downgrade review in status '{Status}'.");
        }

        Status = DowngradeReviewStatus.Applied;
        ConfirmedByOperatorId = confirmedByOperatorId;
        AppliedAt = appliedAt;
    }

    public void MarkExpired()
    {
        if (Status == DowngradeReviewStatus.PendingConfirmation)
        {
            Status = DowngradeReviewStatus.Expired;
        }
    }
}
