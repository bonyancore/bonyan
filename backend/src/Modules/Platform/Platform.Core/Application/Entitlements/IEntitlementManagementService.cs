using Construction.Kernel;
using Construction.Platform.Contracts.Entitlements;

namespace Construction.Platform.Core.Application.Entitlements;

public sealed record GrantOrUpdateEntitlementCommand(
    Guid TenantId,
    string ModuleCode,
    EntitlementSource Source,
    string? PlanCode,
    EntitlementStatus Status,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    string? LimitsOverrideJson = null,
    IReadOnlyList<string>? FeaturesAdd = null,
    IReadOnlyList<string>? FeaturesRemove = null,
    string? ContractRef = null,
    string? Reason = null,
    Guid? ChangedByOperatorId = null);

public sealed record TransitionEntitlementStatusCommand(
    Guid TenantId,
    string ModuleCode,
    EntitlementStatus NewStatus,
    DateOnly? NewEndsOn,
    string? Reason = null,
    Guid? ChangedByOperatorId = null);

public sealed record EntitlementMutationResult(
    Guid EntitlementId,
    string ModuleCode,
    EntitlementStatus? PreviousStatus,
    EntitlementStatus NewStatus,
    long EntitlementsVersion);

/// <summary>
/// Application-layer transactional entitlement mutation contract (Spec 17 §4.3, §4.4, BR-CTL-01, BR-CTL-02, BR-CTL-07).
/// Atomically persists entitlement state, appends <c>platform.entitlement_history</c>, increments
/// <c>platform.tenants.entitlements_version</c>, enqueues <c>platform.entitlement.changed.v1</c> to the outbox,
/// and invalidates the local cache strictly after commit.
/// </summary>
public interface IEntitlementManagementService
{
    Task<Result<EntitlementMutationResult>> GrantOrUpdateAsync(
        GrantOrUpdateEntitlementCommand command,
        CancellationToken cancellationToken = default);

    Task<Result<EntitlementMutationResult>> TransitionStatusAsync(
        TransitionEntitlementStatusCommand command,
        CancellationToken cancellationToken = default);
}
