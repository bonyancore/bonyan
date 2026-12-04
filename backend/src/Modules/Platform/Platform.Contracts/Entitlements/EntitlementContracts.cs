namespace Construction.Platform.Contracts.Entitlements;

/// <summary>
/// Stored lifecycle status of a tenant module entitlement (Spec 17 §5.1).
/// </summary>
public enum EntitlementStatus
{
    Trial,
    Active,
    ReadOnly,
    Suspended
}

/// <summary>
/// Effective runtime access state evaluated for a tenant and module on a given tenant-local business date
/// (Spec 17 §5.1, §6 BR-CTL-01).
/// </summary>
public enum EffectiveEntitlementStatus
{
    NotEnabled,
    Trial,
    Active,
    ReadOnly,
    Suspended
}

/// <summary>
/// Origin of a tenant module entitlement row (Spec 17 §4.3).
/// </summary>
public enum EntitlementSource
{
    Plan,
    Addon,
    Trial,
    Promo,
    Manual
}

/// <summary>
/// Classification of a module in <c>platform.module_catalog</c> (Spec 17 §4.1, §4.3).
/// </summary>
public enum ModuleKind
{
    Foundation,
    Module,
    Addon
}

public sealed record SectionCatalogDto(
    string Code,
    string NameAr,
    string NameEn,
    int SortOrder);

public sealed record ModuleCatalogDto(
    string Code,
    string SectionCode,
    string NameAr,
    string NameEn,
    ModuleKind Kind,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<string> Features,
    string Release,
    bool IsSellable);

public sealed record ModuleEntitlementDto(
    string ModuleCode,
    string SectionCode,
    ModuleKind Kind,
    EntitlementStatus? StoredStatus,
    EffectiveEntitlementStatus EffectiveStatus,
    EntitlementSource? Source,
    string? PlanCode,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    IReadOnlyList<string> Features,
    IReadOnlyDictionary<string, decimal> Limits);

public sealed record EntitlementSnapshotDto(
    Guid TenantId,
    string PlanCode,
    long Version,
    DateOnly EvaluatedOn,
    IReadOnlyList<SectionCatalogDto> Sections,
    IReadOnlyList<ModuleEntitlementDto> Modules);

/// <summary>
/// Evaluation outcome for a numeric plan/entitlement limit check (Spec 17 §4.5, BR-CTL-08):
/// warn at 80% utilization, block at 100%.
/// </summary>
public enum LimitCheckStatus
{
    Allowed,
    Warning,
    Exceeded,
    Unavailable
}

public sealed record LimitCheckResultDto(
    string Metric,
    decimal CurrentUsage,
    decimal? Limit,
    LimitCheckStatus Status,
    decimal? UtilizationPercent)
{
    public bool IsAllowed => Status is LimitCheckStatus.Allowed or LimitCheckStatus.Warning;
    public bool IsWarning => Status == LimitCheckStatus.Warning;
}

/// <summary>
/// Runtime module entitlement service contract (Spec 17 §3, §4.4, BR-CTL-01, BR-CTL-06, BR-CTL-07).
/// Exposed via <c>Platform.Contracts</c> so every module can check entitlements without depending on Platform.Infrastructure.
/// </summary>
public interface IEntitlementService
{
    Task<EffectiveEntitlementStatus> GetModuleStatusAsync(
        Guid tenantId,
        string moduleCode,
        CancellationToken cancellationToken = default);

    Task<bool> IsEnabledAsync(
        Guid tenantId,
        string moduleCode,
        string? featureCode = null,
        CancellationToken cancellationToken = default);

    Task<EntitlementSnapshotDto> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<LimitCheckResultDto> CheckLimitAsync(
        Guid tenantId,
        string metric,
        decimal currentUsage,
        CancellationToken cancellationToken = default);

    void InvalidateTenantCache(Guid tenantId);
}

/// <summary>
/// Integration event published when a tenant's module entitlements change (Spec 17 §4.4, §8).
/// </summary>
public sealed record EntitlementChangedEvent(
    Guid TenantId,
    string ModuleCode,
    string? PreviousStatus,
    string NewStatus,
    long EntitlementsVersion,
    DateTimeOffset ChangedAt)
{
    public const string EventTypeName = "platform.entitlement.changed.v1";
}
