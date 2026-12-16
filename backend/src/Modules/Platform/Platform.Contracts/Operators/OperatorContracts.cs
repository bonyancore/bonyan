using Construction.Platform.Contracts.Entitlements;

namespace Construction.Platform.Contracts.Operators;

// ============================================================================
// Operator Auth & MFA (Spec 00 §3.8, PLT-111)
// ============================================================================

public sealed record OperatorLoginRequest(
    string Email,
    string Password,
    string TotpCode);

public sealed record OperatorLoginResponse(
    string AccessToken,
    int ExpiresInSeconds,
    Guid OperatorId,
    string Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public sealed record OperatorMfaEnrollRequest(
    string Email,
    string Password);

public sealed record OperatorMfaEnrollResponse(
    Guid OperatorId,
    string Email,
    string SecretBase32,
    string OtpAuthUri);

public sealed record OperatorMfaActivateRequest(
    string Email,
    string Password,
    string TotpCode);

// ============================================================================
// Operator Tenant Provisioning & Inspection (Spec 01 §7.1, Spec 17 §7)
// ============================================================================

public sealed record CreateTenantRequest(
    string Code,
    string? NameAr,
    string? NameEn,
    string PlanCode,
    string AdminEmail,
    string? AdminFullNameAr = null,
    string? AdminFullNameEn = null,
    string BaseCurrency = "EGP",
    string TimeZone = "Africa/Cairo",
    string DefaultLocale = "ar",
    string CountryCode = "EG");

public sealed record CreateTenantResponse(
    Guid TenantId,
    string Code,
    string Status,
    string PlanCode,
    Guid AdminUserId,
    string AdminEmail,
    long EntitlementsVersion);

public sealed record RetryProvisioningRequest(
    string? AdminEmail = null,
    string? AdminFullNameAr = null,
    string? AdminFullNameEn = null);

public sealed record TenantSummaryDto(
    Guid Id,
    string Code,
    string? NameAr,
    string? NameEn,
    string Status,
    string PlanCode,
    long EntitlementsVersion);

public sealed record TenantDetailDto(
    Guid Id,
    string Code,
    string? NameAr,
    string? NameEn,
    string Status,
    string PlanCode,
    string BaseCurrency,
    string TimeZone,
    string DefaultLocale,
    string CountryCode,
    long PermissionsVersion,
    long EntitlementsVersion,
    IReadOnlyList<ModuleEntitlementDto> Entitlements);

// ============================================================================
// Plans & Module Catalogue (Spec 17 §4.2, §7)
// ============================================================================

public sealed record PlanModuleDefaultDto(
    string ModuleCode,
    bool Included);

public sealed record PlanDto(
    string Code,
    string NameAr,
    string NameEn,
    int TierRank,
    bool IsAvailableForNewSubscriptions,
    IReadOnlyList<PlanModuleDefaultDto> Modules);

public sealed record PublicPlanDto(
    string Code,
    string NameAr,
    string NameEn,
    int TierRank,
    IReadOnlyList<PlanModuleDefaultDto> IncludedModules);

public sealed record PlanModuleInput(
    string ModuleCode,
    bool Included);

public sealed record CreatePlanRequest(
    string Code,
    string NameAr,
    string NameEn,
    int TierRank,
    bool IsAvailableForNewSubscriptions,
    IReadOnlyList<PlanModuleInput> Modules);

public sealed record UpdatePlanRequest(
    string NameAr,
    string NameEn,
    int TierRank,
    bool IsAvailableForNewSubscriptions,
    IReadOnlyList<PlanModuleInput> Modules);

public sealed record OperatorCatalogDto(
    IReadOnlyList<SectionCatalogDto> Sections,
    IReadOnlyList<ModuleCatalogDto> Modules);

// ============================================================================
// Two-Phase Tenant Plan Changes (Spec 17 §7, §8, BR-CTL-09)
// ============================================================================

public sealed record ChangeTenantPlanRequest(
    string TargetPlanCode,
    string Reason);

public sealed record ConfirmPlanDowngradeRequest(
    Guid ReviewId,
    string Reason);

public enum PlanChangeOutcomeStatus
{
    Applied,
    PendingConfirmation,
    UsageVerificationUnavailable,
    ExceedsUsage
}

public sealed record UsageViolationDto(
    string Metric,
    decimal CurrentUsage,
    decimal TargetLimit);

public sealed record ChangeTenantPlanResponse(
    Guid TenantId,
    string CurrentPlanCode,
    string TargetPlanCode,
    bool Applied,
    PlanChangeOutcomeStatus Status,
    Guid? ReviewId = null,
    DateTimeOffset? ExpiresAt = null,
    IReadOnlyList<UsageViolationDto>? Violations = null,
    long? EntitlementsVersion = null);

/// <summary>
/// Integration event published when a tenant's plan changes (Spec 17 §8).
/// </summary>
public sealed record PlanChangedEvent(
    Guid TenantId,
    string PreviousPlanCode,
    string NewPlanCode,
    long EntitlementsVersion,
    DateTimeOffset ChangedAt)
{
    public const string EventTypeName = "platform.tenant.plan_changed.v1";
}

/// <summary>
/// Integration event published when a user invitation is created or re-issued (Spec 01 §8.1).
/// Never carries the raw invitation token.
/// </summary>
public sealed record UserInvitedEvent(
    Guid UserId,
    string Email,
    IReadOnlyList<string> RoleCodes,
    Guid InvitedBy,
    Guid InvitationId,
    DateTimeOffset ExpiresAt)
{
    public const string EventTypeName = "platform.user.invited.v1";
}
