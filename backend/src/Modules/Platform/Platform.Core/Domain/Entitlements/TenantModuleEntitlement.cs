using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;

namespace Construction.Platform.Core.Domain.Entitlements;

/// <summary>
/// Per-tenant entitlement row in <c>platform.tenant_module_entitlements</c>
/// (Spec 17 §4.3, §5.1, §6 BR-CTL-01, BR-CTL-02, BR-CTL-03).
/// </summary>
public sealed class TenantModuleEntitlement : ITenantScopedEntity
{
    public const string EmptyLimitsJson = "{}";

    private TenantModuleEntitlement() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string ModuleCode { get; private set; } = default!;
    public EntitlementSource Source { get; private set; }
    public string? PlanCode { get; private set; }
    public EntitlementStatus Status { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public DateOnly? EndsOn { get; private set; }
    public string LimitsOverrideJson { get; private set; } = EmptyLimitsJson;
    public string[] FeaturesAdd { get; private set; } = [];
    public string[] FeaturesRemove { get; private set; } = [];
    public string? ContractRef { get; private set; }
    public string? Reason { get; private set; }
    public uint RowVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static TenantModuleEntitlement Create(
        Guid id,
        TenantId tenantId,
        string moduleCode,
        EntitlementSource source,
        string? planCode,
        EntitlementStatus status,
        DateOnly startsOn,
        DateOnly? endsOn,
        DateTimeOffset nowUtc,
        string? limitsOverrideJson = null,
        IEnumerable<string>? featuresAdd = null,
        IEnumerable<string>? featuresRemove = null,
        string? contractRef = null,
        string? reason = null)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Entitlement id is required.");
        }

        if (tenantId.Value == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Tenant id is required.");
        }

        if (string.IsNullOrWhiteSpace(moduleCode))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Module code is required.");
        }

        var normalizedCode = moduleCode.Trim().ToLowerInvariant();
        if (Release1ModuleCatalog.IsFoundationModule(normalizedCode)
            && status is EntitlementStatus.ReadOnly or EntitlementStatus.Suspended)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.FoundationModuleImmutable,
                $"Foundation module '{normalizedCode}' cannot be set to '{status}'.");
        }

        if (endsOn.HasValue && endsOn.Value < startsOn)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.ValidationFailed,
                "Entitlement ends_on cannot be earlier than starts_on.");
        }

        return new TenantModuleEntitlement
        {
            Id = id,
            TenantId = tenantId,
            ModuleCode = normalizedCode,
            Source = source,
            PlanCode = string.IsNullOrWhiteSpace(planCode) ? null : planCode.Trim().ToLowerInvariant(),
            Status = status,
            StartsOn = startsOn,
            EndsOn = endsOn,
            LimitsOverrideJson = string.IsNullOrWhiteSpace(limitsOverrideJson) ? EmptyLimitsJson : limitsOverrideJson.Trim(),
            FeaturesAdd = NormalizeFeatureList(featuresAdd),
            FeaturesRemove = NormalizeFeatureList(featuresRemove),
            ContractRef = string.IsNullOrWhiteSpace(contractRef) ? null : contractRef.Trim(),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
    }

    /// <summary>
    /// Computes the authoritative effective runtime status for a module on <paramref name="tenantToday"/>
    /// (tenant local timezone, <c>Africa/Cairo</c> default) per Spec 17 §5.1 and BR-CTL-01:
    /// - Foundation module -> always <see cref="EffectiveEntitlementStatus.Active"/>.
    /// - Missing row -> <see cref="EffectiveEntitlementStatus.NotEnabled"/>.
    /// - Explicit <see cref="EntitlementStatus.Suspended"/> -> <see cref="EffectiveEntitlementStatus.Suspended"/>.
    /// - Explicit <see cref="EntitlementStatus.ReadOnly"/> -> <see cref="EffectiveEntitlementStatus.ReadOnly"/>.
    /// - <see cref="EntitlementStatus.Active"/> / <see cref="EntitlementStatus.Trial"/> with future <c>starts_on &gt; today</c> -> <see cref="EffectiveEntitlementStatus.NotEnabled"/>.
    /// - <see cref="EntitlementStatus.Active"/> / <see cref="EntitlementStatus.Trial"/> with expired <c>ends_on &lt; today</c> -> <see cref="EffectiveEntitlementStatus.ReadOnly"/>.
    /// - Otherwise -> <see cref="EffectiveEntitlementStatus.Active"/> or <see cref="EffectiveEntitlementStatus.Trial"/>.
    /// </summary>
    public static EffectiveEntitlementStatus EvaluateEffectiveStatus(
        bool isFoundation,
        TenantModuleEntitlement? entitlement,
        DateOnly tenantToday)
    {
        if (isFoundation)
        {
            return EffectiveEntitlementStatus.Active;
        }

        if (entitlement is null)
        {
            return EffectiveEntitlementStatus.NotEnabled;
        }

        return entitlement.GetEffectiveStatus(tenantToday);
    }

    public EffectiveEntitlementStatus GetEffectiveStatus(DateOnly tenantToday)
    {
        if (Release1ModuleCatalog.IsFoundationModule(ModuleCode))
        {
            return EffectiveEntitlementStatus.Active;
        }

        return Status switch
        {
            EntitlementStatus.Suspended => EffectiveEntitlementStatus.Suspended,
            EntitlementStatus.ReadOnly => EffectiveEntitlementStatus.ReadOnly,
            EntitlementStatus.Active or EntitlementStatus.Trial when StartsOn > tenantToday =>
                EffectiveEntitlementStatus.NotEnabled,
            EntitlementStatus.Active or EntitlementStatus.Trial when EndsOn.HasValue && EndsOn.Value < tenantToday =>
                EffectiveEntitlementStatus.ReadOnly,
            EntitlementStatus.Trial => EffectiveEntitlementStatus.Trial,
            EntitlementStatus.Active => EffectiveEntitlementStatus.Active,
            _ => EffectiveEntitlementStatus.NotEnabled
        };
    }

    public void TransitionTo(
        EntitlementStatus newStatus,
        DateOnly? newEndsOn,
        string? reason,
        DateTimeOffset nowUtc)
    {
        // BR-CTL-01: Foundation modules cannot be disabled or set read-only.
        if (Release1ModuleCatalog.IsFoundationModule(ModuleCode)
            && newStatus is EntitlementStatus.ReadOnly or EntitlementStatus.Suspended)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.FoundationModuleImmutable,
                $"Foundation module '{ModuleCode}' cannot be transitioned to '{newStatus}'.");
        }

        if (newEndsOn.HasValue && newEndsOn.Value < StartsOn)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.ValidationFailed,
                "Entitlement ends_on cannot be earlier than starts_on.");
        }

        Status = newStatus;
        EndsOn = newEndsOn;
        if (reason is not null)
        {
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        }

        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Updates mutable entitlement attributes (source, plan, status, end date, limit overrides,
    /// feature adjustments, contract reference, and reason) while enforcing BR-CTL-01 foundation
    /// immutability and date invariants. <see cref="StartsOn"/> remains immutable once created.
    /// </summary>
    public void Update(
        EntitlementSource source,
        string? planCode,
        EntitlementStatus newStatus,
        DateOnly? newEndsOn,
        string? limitsOverrideJson,
        IEnumerable<string>? featuresAdd,
        IEnumerable<string>? featuresRemove,
        string? contractRef,
        string? reason,
        DateTimeOffset nowUtc)
    {
        if (Release1ModuleCatalog.IsFoundationModule(ModuleCode)
            && newStatus is EntitlementStatus.ReadOnly or EntitlementStatus.Suspended)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.FoundationModuleImmutable,
                $"Foundation module '{ModuleCode}' cannot be transitioned to '{newStatus}'.");
        }

        if (newEndsOn.HasValue && newEndsOn.Value < StartsOn)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.ValidationFailed,
                "Entitlement ends_on cannot be earlier than starts_on.");
        }

        Source = source;
        PlanCode = string.IsNullOrWhiteSpace(planCode) ? null : planCode.Trim().ToLowerInvariant();
        Status = newStatus;
        EndsOn = newEndsOn;
        if (limitsOverrideJson is not null)
        {
            LimitsOverrideJson = string.IsNullOrWhiteSpace(limitsOverrideJson)
                ? EmptyLimitsJson
                : limitsOverrideJson.Trim();
        }

        if (featuresAdd is not null)
        {
            FeaturesAdd = NormalizeFeatureList(featuresAdd);
        }

        if (featuresRemove is not null)
        {
            FeaturesRemove = NormalizeFeatureList(featuresRemove);
        }

        if (contractRef is not null)
        {
            ContractRef = string.IsNullOrWhiteSpace(contractRef) ? null : contractRef.Trim();
        }

        if (reason is not null)
        {
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        }

        UpdatedAt = nowUtc;
    }

    private static string[] NormalizeFeatureList(IEnumerable<string>? features) =>
        (features ?? [])
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();
}

/// <summary>
/// Append-only history row in <c>platform.entitlement_history</c> (Spec 17 §4.3).
/// </summary>
public sealed class EntitlementHistoryEntry : ITenantScopedEntity
{
    private EntitlementHistoryEntry() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid EntitlementId { get; private set; }
    public string ModuleCode { get; private set; } = default!;
    public EntitlementStatus? PreviousStatus { get; private set; }
    public EntitlementStatus NewStatus { get; private set; }
    public EntitlementSource Source { get; private set; }
    public string? PlanCode { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public DateOnly? EndsOn { get; private set; }
    public Guid? ChangedByOperatorId { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset At { get; private set; }

    public static EntitlementHistoryEntry Create(
        Guid id,
        TenantId tenantId,
        Guid entitlementId,
        string moduleCode,
        EntitlementStatus? previousStatus,
        EntitlementStatus newStatus,
        EntitlementSource source,
        string? planCode,
        DateOnly startsOn,
        DateOnly? endsOn,
        Guid? changedByOperatorId,
        string? reason,
        DateTimeOffset atUtc)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || entitlementId == Guid.Empty || string.IsNullOrWhiteSpace(moduleCode))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Entitlement history identifiers are required.");
        }

        return new EntitlementHistoryEntry
        {
            Id = id,
            TenantId = tenantId,
            EntitlementId = entitlementId,
            ModuleCode = moduleCode.Trim().ToLowerInvariant(),
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            Source = source,
            PlanCode = string.IsNullOrWhiteSpace(planCode) ? null : planCode.Trim().ToLowerInvariant(),
            StartsOn = startsOn,
            EndsOn = endsOn,
            ChangedByOperatorId = changedByOperatorId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            At = atUtc
        };
    }
}

/// <summary>
/// Enforces BR-CTL-01 (foundation immutability) and BR-CTL-02 (hard dependency validation)
/// across a tenant's module entitlement set (Spec 17 §4.1, §6, §12).
/// </summary>
public static class EntitlementDependencyValidator
{
    /// <summary>
    /// Validates that <paramref name="moduleCode"/> can be granted/enabled given the tenant's currently
    /// enabled modules (<see cref="EffectiveEntitlementStatus.Active"/> or <see cref="EffectiveEntitlementStatus.Trial"/>).
    /// Returns <c>422 platform.dependency_missing</c> if any hard dependency is missing or inactive (BR-CTL-02).
    /// </summary>
    public static Result ValidateCanEnable(
        string moduleCode,
        IReadOnlyCollection<ModuleCatalogItem> catalog,
        IReadOnlySet<string> currentlyEnabledModuleCodes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(currentlyEnabledModuleCodes);

        if (string.IsNullOrWhiteSpace(moduleCode))
        {
            return Result.Failure(Error.Validation(PlatformErrorCodes.ValidationFailed, "Module code is required."));
        }

        var normalized = moduleCode.Trim().ToLowerInvariant();
        var catalogByCode = catalog.ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);
        if (!catalogByCode.TryGetValue(normalized, out var target))
        {
            return Result.Failure(Error.Validation(
                PlatformErrorCodes.ValidationFailed,
                $"Unknown module code '{normalized}'."));
        }

        var missingDeps = target.DependsOn
            .Where(dep =>
                !(catalogByCode.TryGetValue(dep, out var depItem) && depItem.IsFoundation)
                && !currentlyEnabledModuleCodes.Contains(dep))
            .OrderBy(dep => dep, StringComparer.Ordinal)
            .ToArray();

        if (missingDeps.Length > 0)
        {
            return Result.Failure(Error.Validation(
                PlatformErrorCodes.DependencyMissing,
                $"Module '{normalized}' requires enabled dependency module(s): {string.Join(", ", missingDeps)}."));
        }

        return Result.Success();
    }

    /// <summary>
    /// Validates that <paramref name="moduleCode"/> can be disabled/suspended/removed:
    /// - Rejects foundation modules with <c>platform.foundation_module_immutable</c> (BR-CTL-01).
    /// - Rejects removal while any enabled dependent module still depends on it with <c>platform.dependency_missing</c> (BR-CTL-02).
    /// </summary>
    public static Result ValidateCanDisable(
        string moduleCode,
        IReadOnlyCollection<ModuleCatalogItem> catalog,
        IReadOnlySet<string> currentlyEnabledModuleCodes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(currentlyEnabledModuleCodes);

        if (string.IsNullOrWhiteSpace(moduleCode))
        {
            return Result.Failure(Error.Validation(PlatformErrorCodes.ValidationFailed, "Module code is required."));
        }

        var normalized = moduleCode.Trim().ToLowerInvariant();
        var catalogByCode = catalog.ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);
        if (!catalogByCode.TryGetValue(normalized, out var target))
        {
            return Result.Failure(Error.Validation(
                PlatformErrorCodes.ValidationFailed,
                $"Unknown module code '{normalized}'."));
        }

        if (target.IsFoundation)
        {
            return Result.Failure(Error.Validation(
                PlatformErrorCodes.FoundationModuleImmutable,
                $"Foundation module '{normalized}' cannot be disabled."));
        }

        var activeDependents = catalog
            .Where(m => !m.IsFoundation
                        && currentlyEnabledModuleCodes.Contains(m.Code)
                        && m.DependsOn.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            .Select(m => m.Code)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        if (activeDependents.Length > 0)
        {
            return Result.Failure(Error.Validation(
                PlatformErrorCodes.DependencyMissing,
                $"Cannot disable module '{normalized}' while dependent module(s) remain enabled: {string.Join(", ", activeDependents)}."));
        }

        return Result.Success();
    }
}
