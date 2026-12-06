using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Entitlements;

/// <summary>
/// PostgreSQL-backed module entitlement service with double-key memory caching (Spec 17 §3, §4.4, §5.1, BR-CTL-01..08):
/// - Version/metadata key: <c>ent_ver:{tenantId}</c> (10s absolute expiration)
/// - Snapshot key: <c>ent_snap:{tenantId}:{version}:{yyyyMMdd}</c> (60s absolute expiration)
/// Missing non-foundation rows fail closed (<see cref="EffectiveEntitlementStatus.NotEnabled"/>);
/// runtime never falls back to <c>plan_module_defaults</c>.
/// Transient database failures fail closed without caching failure state.
/// </summary>
public sealed class EntitlementService : IEntitlementService, IEntitlementManagementService
{
    private static readonly TimeSpan VersionCacheTtl = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SnapshotCacheTtl = TimeSpan.FromSeconds(60);

    private readonly PlatformDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly ITenantSetter _tenantSetter;
    private readonly IOutbox _outbox;
    private readonly IClock _clock;
    private readonly ILogger<EntitlementService> _logger;

    public EntitlementService(
        PlatformDbContext db,
        IMemoryCache cache,
        ITenantSetter tenantSetter,
        IOutbox outbox,
        IClock clock,
        ILogger<EntitlementService> logger)
    {
        _db = db;
        _cache = cache;
        _tenantSetter = tenantSetter;
        _outbox = outbox;
        _clock = clock;
        _logger = logger;
    }

    public async Task<EffectiveEntitlementStatus> GetModuleStatusAsync(
        Guid tenantId,
        string moduleCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(moduleCode))
        {
            return EffectiveEntitlementStatus.NotEnabled;
        }

        var normalized = moduleCode.Trim().ToLowerInvariant();
        if (Release1ModuleCatalog.IsFoundationModule(normalized))
        {
            return EffectiveEntitlementStatus.Active;
        }

        if (tenantId == Guid.Empty)
        {
            return EffectiveEntitlementStatus.NotEnabled;
        }

        var snapshot = await TryGetSnapshotCoreAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return EffectiveEntitlementStatus.NotEnabled;
        }

        var module = snapshot.Modules.FirstOrDefault(
            m => string.Equals(m.ModuleCode, normalized, StringComparison.OrdinalIgnoreCase));

        return module?.EffectiveStatus ?? EffectiveEntitlementStatus.NotEnabled;
    }

    public async Task<bool> IsEnabledAsync(
        Guid tenantId,
        string moduleCode,
        string? featureCode = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(moduleCode))
        {
            return false;
        }

        var normalizedModule = moduleCode.Trim().ToLowerInvariant();
        if (Release1ModuleCatalog.IsFoundationModule(normalizedModule) && string.IsNullOrWhiteSpace(featureCode))
        {
            return true;
        }

        if (tenantId == Guid.Empty)
        {
            return false;
        }

        var snapshot = await TryGetSnapshotCoreAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return false;
        }

        var module = snapshot.Modules.FirstOrDefault(
            m => string.Equals(m.ModuleCode, normalizedModule, StringComparison.OrdinalIgnoreCase));

        if (module is null || module.EffectiveStatus is not (EffectiveEntitlementStatus.Active or EffectiveEntitlementStatus.Trial))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(featureCode))
        {
            return true;
        }

        var normalizedFeature = featureCode.Trim().ToLowerInvariant();
        return module.Features.Contains(normalizedFeature, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<EntitlementSnapshotDto> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await TryGetSnapshotCoreAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (snapshot is not null)
        {
            return snapshot;
        }

        // Fail-closed minimal snapshot (foundation modules only) when tenant does not exist or DB fails
        var today = TenantBusinessDate.Today(_clock, null);
        return new EntitlementSnapshotDto(
            TenantId: tenantId,
            PlanCode: "unknown",
            Version: 0,
            EvaluatedOn: today,
            Sections: Release1ModuleCatalog.Sections
                .OrderBy(s => s.SortOrder)
                .Select(s => new SectionCatalogDto(s.Code, s.NameAr, s.NameEn, s.SortOrder))
                .ToArray(),
            Modules: Release1ModuleCatalog.Modules
                .Where(m => m.IsFoundation)
                .Select(m => new ModuleEntitlementDto(
                    ModuleCode: m.Code,
                    SectionCode: m.SectionCode,
                    Kind: m.Kind,
                    StoredStatus: EntitlementStatus.Active,
                    EffectiveStatus: EffectiveEntitlementStatus.Active,
                    Source: EntitlementSource.Plan,
                    PlanCode: null,
                    StartsOn: null,
                    EndsOn: null,
                    Features: m.Features,
                    Limits: new Dictionary<string, decimal>(StringComparer.Ordinal)))
                .ToArray());
    }

    public async Task<LimitCheckResultDto> CheckLimitAsync(
        Guid tenantId,
        string metric,
        decimal currentUsage,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(metric))
        {
            return new LimitCheckResultDto(
                metric ?? string.Empty,
                currentUsage,
                null,
                LimitCheckStatus.Unavailable,
                null);
        }

        var normalizedMetric = metric.Trim().ToLowerInvariant();
        var snapshot = await TryGetSnapshotCoreAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            // Fail closed: an unavailable snapshot or DB failure must never return Allowed.
            return new LimitCheckResultDto(
                normalizedMetric,
                currentUsage,
                null,
                LimitCheckStatus.Unavailable,
                null);
        }

        decimal? effectiveLimit = null;
        foreach (var module in snapshot.Modules)
        {
            if (module.EffectiveStatus is EffectiveEntitlementStatus.NotEnabled or EffectiveEntitlementStatus.Suspended)
            {
                continue;
            }

            foreach (var kv in module.Limits)
            {
                if (string.Equals(kv.Key, normalizedMetric, StringComparison.OrdinalIgnoreCase))
                {
                    effectiveLimit = effectiveLimit.HasValue
                        ? Math.Max(effectiveLimit.Value, kv.Value)
                        : kv.Value;
                }
            }
        }

        return InMemoryEntitlementService.EvaluateLimit(normalizedMetric, currentUsage, effectiveLimit);
    }

    public void InvalidateTenantCache(Guid tenantId)
    {
        if (tenantId != Guid.Empty)
        {
            _cache.Remove(VersionCacheKey(tenantId));
        }
    }

    public async Task<Result<EntitlementMutationResult>> GrantOrUpdateAsync(
        GrantOrUpdateEntitlementCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.TenantId == Guid.Empty || string.IsNullOrWhiteSpace(command.ModuleCode))
        {
            return Result.Failure<EntitlementMutationResult>(
                Error.Validation(PlatformErrorCodes.ValidationFailed, "TenantId and ModuleCode are required."));
        }

        var normalizedCode = command.ModuleCode.Trim().ToLowerInvariant();
        var tenantIdVo = TenantId.From(command.TenantId);
        var nowUtc = _clock.UtcNow;

        using var tenantScope = _tenantSetter.BeginScope(tenantIdVo);

        var catalog = await _db.ModuleCatalog.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var targetModule = catalog.FirstOrDefault(m => string.Equals(m.Code, normalizedCode, StringComparison.OrdinalIgnoreCase));
        if (targetModule is null)
        {
            return Result.Failure<EntitlementMutationResult>(
                Error.Validation(PlatformErrorCodes.ValidationFailed, $"Unknown module code '{normalizedCode}'."));
        }

        var tenant = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == command.TenantId)
            .Select(t => new { t.Id, t.TimeZone })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<EntitlementMutationResult>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        var today = TenantBusinessDate.Today(_clock, tenant.TimeZone);
        var existingRows = await _db.TenantModuleEntitlements
            .Where(e => e.TenantId == tenantIdVo)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = existingRows.FirstOrDefault(
            e => string.Equals(e.ModuleCode, normalizedCode, StringComparison.OrdinalIgnoreCase));

        var currentlyEnabled = BuildEnabledSet(catalog, existingRows, today);

        if (command.Status is EntitlementStatus.Active or EntitlementStatus.Trial)
        {
            var depCheck = EntitlementDependencyValidator.ValidateCanEnable(normalizedCode, catalog, currentlyEnabled);
            if (depCheck.IsFailure)
            {
                return Result.Failure<EntitlementMutationResult>(depCheck.Error);
            }
        }
        else
        {
            var disableCheck = EntitlementDependencyValidator.ValidateCanDisable(normalizedCode, catalog, currentlyEnabled);
            if (disableCheck.IsFailure)
            {
                return Result.Failure<EntitlementMutationResult>(disableCheck.Error);
            }
        }

        EntitlementStatus? previousStatus = existing?.Status;
        Guid entitlementId;
        long newVersion;

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            TenantModuleEntitlement persisted;
            if (existing is null)
            {
                persisted = TenantModuleEntitlement.Create(
                    Guid.NewGuid(),
                    tenantIdVo,
                    normalizedCode,
                    command.Source,
                    command.PlanCode,
                    command.Status,
                    command.StartsOn,
                    command.EndsOn,
                    nowUtc,
                    command.LimitsOverrideJson,
                    command.FeaturesAdd,
                    command.FeaturesRemove,
                    command.ContractRef,
                    command.Reason);

                _db.TenantModuleEntitlements.Add(persisted);
            }
            else
            {
                existing.Update(
                    command.Source,
                    command.PlanCode,
                    command.Status,
                    command.EndsOn,
                    command.LimitsOverrideJson,
                    command.FeaturesAdd,
                    command.FeaturesRemove,
                    command.ContractRef,
                    command.Reason,
                    nowUtc);
                persisted = existing;
            }

            entitlementId = persisted.Id;

            // History always records the exact persisted entity state so entity and history cannot disagree.
            var history = EntitlementHistoryEntry.Create(
                Guid.NewGuid(),
                tenantIdVo,
                persisted.Id,
                persisted.ModuleCode,
                previousStatus,
                persisted.Status,
                persisted.Source,
                persisted.PlanCode,
                persisted.StartsOn,
                persisted.EndsOn,
                command.ChangedByOperatorId,
                persisted.Reason,
                nowUtc);

            _db.EntitlementHistory.Add(history);

            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            newVersion = await IncrementEntitlementsVersionAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

            var evt = new EntitlementChangedEvent(
                command.TenantId,
                normalizedCode,
                previousStatus?.ToString().ToLowerInvariant(),
                command.Status.ToString().ToLowerInvariant(),
                newVersion,
                nowUtc);

            var envelope = new EventEnvelope<EntitlementChangedEvent>(
                EventId: Ids.New(),
                Type: EntitlementChangedEvent.EventTypeName,
                OccurredAt: nowUtc,
                TenantId: command.TenantId,
                ProjectId: null,
                ActorId: command.ChangedByOperatorId,
                CorrelationId: Ids.New(),
                CausationId: null,
                Payload: evt);

            await _outbox.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);

            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        // BR-CTL-07: Invalidate local cache strictly AFTER commit succeeds
        InvalidateTenantCache(command.TenantId);

        return Result.Success(new EntitlementMutationResult(
            entitlementId,
            normalizedCode,
            previousStatus,
            command.Status,
            newVersion));
    }

    public async Task<Result<EntitlementMutationResult>> TransitionStatusAsync(
        TransitionEntitlementStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.TenantId == Guid.Empty || string.IsNullOrWhiteSpace(command.ModuleCode))
        {
            return Result.Failure<EntitlementMutationResult>(
                Error.Validation(PlatformErrorCodes.ValidationFailed, "TenantId and ModuleCode are required."));
        }

        var normalizedCode = command.ModuleCode.Trim().ToLowerInvariant();
        var tenantIdVo = TenantId.From(command.TenantId);
        using var tenantScope = _tenantSetter.BeginScope(tenantIdVo);

        var existing = await _db.TenantModuleEntitlements
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.TenantId == tenantIdVo && e.ModuleCode == normalizedCode, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            if (Release1ModuleCatalog.IsFoundationModule(normalizedCode))
            {
                return Result.Failure<EntitlementMutationResult>(
                    Error.Validation(
                        PlatformErrorCodes.FoundationModuleImmutable,
                        $"Foundation module '{normalizedCode}' cannot be modified."));
            }

            return Result.Failure<EntitlementMutationResult>(
                Error.NotFound(PlatformErrorCodes.NotFound, $"No entitlement exists for module '{normalizedCode}'."));
        }

        return await GrantOrUpdateAsync(
            new GrantOrUpdateEntitlementCommand(
                TenantId: command.TenantId,
                ModuleCode: normalizedCode,
                Source: existing.Source,
                PlanCode: existing.PlanCode,
                Status: command.NewStatus,
                StartsOn: existing.StartsOn,
                EndsOn: command.NewEndsOn,
                LimitsOverrideJson: existing.LimitsOverrideJson,
                FeaturesAdd: existing.FeaturesAdd,
                FeaturesRemove: existing.FeaturesRemove,
                ContractRef: existing.ContractRef,
                Reason: command.Reason,
                ChangedByOperatorId: command.ChangedByOperatorId),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<EntitlementSnapshotDto?> TryGetSnapshotCoreAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty)
        {
            return null;
        }

        try
        {
            var meta = await GetTenantMetaAsync(tenantId, cancellationToken).ConfigureAwait(false);
            if (meta is null)
            {
                return null;
            }

            var today = TenantBusinessDate.Today(_clock, meta.TimeZone);
            var snapKey = SnapshotCacheKey(tenantId, meta.EntitlementsVersion, today);
            if (_cache.TryGetValue<EntitlementSnapshotDto>(snapKey, out var cached) && cached is not null)
            {
                return cached;
            }

            var loaded = await LoadSnapshotFromDbAsync(tenantId, meta, today, cancellationToken).ConfigureAwait(false);

            _cache.Set(snapKey, loaded, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = SnapshotCacheTtl
            });

            return loaded;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fail closed on database or infrastructure outage; never cache failure state
            _logger.LogWarning(
                ex,
                "Entitlement lookup failed for TenantId={TenantId}. Failing closed.",
                tenantId);
            return null;
        }
    }

    private async Task<TenantEntitlementMeta?> GetTenantMetaAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var verKey = VersionCacheKey(tenantId);
        if (_cache.TryGetValue<TenantEntitlementMeta>(verKey, out var cachedMeta) && cachedMeta is not null)
        {
            return cachedMeta;
        }

        var row = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new TenantEntitlementMeta(t.EntitlementsVersion, t.PlanCode, t.TimeZone))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        _cache.Set(verKey, row, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = VersionCacheTtl
        });

        return row;
    }

    private async Task<EntitlementSnapshotDto> LoadSnapshotFromDbAsync(
        Guid tenantId,
        TenantEntitlementMeta meta,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var tenantScope = _tenantSetter.BeginScope(tenantIdVo);

        var sections = await _db.SectionCatalog
            .AsNoTracking()
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var modules = await _db.ModuleCatalog
            .AsNoTracking()
            .OrderBy(m => m.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var planDefaults = await _db.PlanModuleDefaults
            .AsNoTracking()
            .Where(d => d.PlanCode == meta.PlanCode)
            .ToDictionaryAsync(d => d.ModuleCode, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        var entitlements = await _db.TenantModuleEntitlements
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e => e.TenantId == tenantIdVo)
            .ToDictionaryAsync(e => e.ModuleCode, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        var sectionDtos = sections
            .Select(s => new SectionCatalogDto(s.Code, s.NameAr, s.NameEn, s.SortOrder))
            .ToArray();

        var moduleDtos = new List<ModuleEntitlementDto>(modules.Count);
        foreach (var module in modules)
        {
            entitlements.TryGetValue(module.Code, out var entitlement);
            planDefaults.TryGetValue(module.Code, out var planDefault);

            // Runtime NEVER falls back to plan_module_defaults for module enablement:
            // missing non-foundation rows evaluate to NotEnabled.
            var effectiveStatus = TenantModuleEntitlement.EvaluateEffectiveStatus(
                module.IsFoundation,
                entitlement,
                today);

            var features = ComputeEffectiveFeatures(module, entitlement, effectiveStatus);
            var limits = ComputeEffectiveLimits(planDefault, entitlement, effectiveStatus);

            moduleDtos.Add(new ModuleEntitlementDto(
                ModuleCode: module.Code,
                SectionCode: module.SectionCode,
                Kind: module.Kind,
                StoredStatus: entitlement?.Status ?? (module.IsFoundation ? EntitlementStatus.Active : null),
                EffectiveStatus: effectiveStatus,
                Source: entitlement?.Source ?? (module.IsFoundation ? EntitlementSource.Plan : null),
                PlanCode: entitlement?.PlanCode ?? (module.IsFoundation ? meta.PlanCode : null),
                StartsOn: entitlement?.StartsOn,
                EndsOn: entitlement?.EndsOn,
                Features: features,
                Limits: limits));
        }

        return new EntitlementSnapshotDto(
            TenantId: tenantId,
            PlanCode: meta.PlanCode,
            Version: meta.EntitlementsVersion,
            EvaluatedOn: today,
            Sections: sectionDtos,
            Modules: moduleDtos);
    }

    private async Task<long> IncrementEntitlementsVersionAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var updated = await _db.Database
            .SqlQuery<long>($"UPDATE platform.tenants SET entitlements_version = entitlements_version + 1 WHERE id = {tenantId} RETURNING entitlements_version AS \"Value\"")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return updated.Count > 0 ? updated[0] : 1L;
    }

    private static HashSet<string> BuildEnabledSet(
        IReadOnlyList<ModuleCatalogItem> catalog,
        IReadOnlyList<TenantModuleEntitlement> entitlements,
        DateOnly today)
    {
        var byCode = entitlements.ToDictionary(e => e.ModuleCode, StringComparer.OrdinalIgnoreCase);
        var enabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var module in catalog)
        {
            byCode.TryGetValue(module.Code, out var row);
            var effective = TenantModuleEntitlement.EvaluateEffectiveStatus(module.IsFoundation, row, today);
            if (effective is EffectiveEntitlementStatus.Active or EffectiveEntitlementStatus.Trial)
            {
                enabled.Add(module.Code);
            }
        }

        return enabled;
    }

    private static string[] ComputeEffectiveFeatures(
        ModuleCatalogItem module,
        TenantModuleEntitlement? entitlement,
        EffectiveEntitlementStatus effectiveStatus)
    {
        if (effectiveStatus is EffectiveEntitlementStatus.NotEnabled or EffectiveEntitlementStatus.Suspended)
        {
            return [];
        }

        var set = new HashSet<string>(module.Features, StringComparer.OrdinalIgnoreCase);
        if (entitlement is not null)
        {
            foreach (var f in entitlement.FeaturesAdd)
            {
                set.Add(f);
            }

            foreach (var f in entitlement.FeaturesRemove)
            {
                set.Remove(f);
            }
        }

        return set.OrderBy(f => f, StringComparer.Ordinal).ToArray();
    }

    public static Dictionary<string, decimal> ComputeEffectiveLimits(
        PlanModuleDefault? planDefault,
        TenantModuleEntitlement? entitlement,
        EffectiveEntitlementStatus effectiveStatus)
    {
        return ComputeEffectiveLimits(planDefault?.LimitsJson, entitlement?.LimitsOverrideJson, effectiveStatus);
    }

    public static Dictionary<string, decimal> ComputeEffectiveLimits(
        string? planDefaultLimitsJson,
        string? limitsOverrideJson,
        EffectiveEntitlementStatus effectiveStatus)
    {
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (effectiveStatus is EffectiveEntitlementStatus.NotEnabled or EffectiveEntitlementStatus.Suspended)
        {
            return result;
        }

        MergeLimitsJson(result, planDefaultLimitsJson);
        MergeLimitsJson(result, limitsOverrideJson);
        return result;
    }

    private static void MergeLimitsJson(Dictionary<string, decimal> target, string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}")
        {
            return;
        }

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Limits JSON payload must be a JSON object.");
        }

        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var key = prop.Name.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            // Spec 01 §4.15: JSON null means unlimited, removing any inherited plan default for this metric.
            if (prop.Value.ValueKind == JsonValueKind.Null)
            {
                target.Remove(key);
                continue;
            }

            if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetDecimal(out var numericValue))
            {
                target[key] = numericValue;
            }
        }
    }

    private sealed record TenantEntitlementMeta(long EntitlementsVersion, string PlanCode, string? TimeZone);

    private static string VersionCacheKey(Guid tenantId) => $"ent_ver:{tenantId:N}";
    private static string SnapshotCacheKey(Guid tenantId, long version, DateOnly today) =>
        $"ent_snap:{tenantId:N}:{version}:{today:yyyyMMdd}";
}
