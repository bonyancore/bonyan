using System.Collections.Concurrent;

namespace Construction.Platform.Contracts.Entitlements;

/// <summary>
/// Thread-safe in-memory fake of <see cref="IEntitlementService"/> for cross-module unit tests without a database
/// (Backend ticket list header rule; follows <see cref="Audit.InMemoryAuditWriter"/> precedent).
/// Foundation modules (<c>platform</c>, <c>core</c>, <c>reporting_basic</c>) are always active (BR-CTL-01).
/// Non-foundation modules fail closed (<see cref="EffectiveEntitlementStatus.NotEnabled"/>) unless explicitly configured.
/// </summary>
public sealed class InMemoryEntitlementService : IEntitlementService
{
    private static readonly HashSet<string> FoundationModules = new(StringComparer.OrdinalIgnoreCase)
    {
        "platform",
        "core",
        "reporting_basic"
    };

    private readonly ConcurrentDictionary<(Guid TenantId, string ModuleCode), ModuleEntry> _entries = new();
    private readonly ConcurrentDictionary<(Guid TenantId, string Metric), decimal> _tenantLimits = new();
    private readonly ConcurrentDictionary<Guid, long> _versions = new();
    private readonly ConcurrentDictionary<Guid, string> _plans = new();

    public sealed record ModuleEntry(
        EffectiveEntitlementStatus Status,
        IReadOnlySet<string> Features,
        IReadOnlyDictionary<string, decimal> Limits,
        EntitlementSource Source = EntitlementSource.Plan,
        DateOnly? StartsOn = null,
        DateOnly? EndsOn = null);

    public int InvalidationCount { get; private set; }

    public void SetTenantPlan(Guid tenantId, string planCode)
    {
        _plans[tenantId] = planCode;
    }

    public void SetTenantLimit(Guid tenantId, string metric, decimal limit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metric);
        _tenantLimits[(tenantId, metric.Trim().ToLowerInvariant())] = limit;
    }

    public void SetModule(
        Guid tenantId,
        string moduleCode,
        EffectiveEntitlementStatus status,
        IEnumerable<string>? features = null,
        IReadOnlyDictionary<string, decimal>? limits = null,
        EntitlementSource source = EntitlementSource.Plan,
        DateOnly? startsOn = null,
        DateOnly? endsOn = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleCode);
        var normalized = moduleCode.Trim().ToLowerInvariant();
        var featureSet = new HashSet<string>(
            (features ?? []).Select(f => f.Trim().ToLowerInvariant()),
            StringComparer.OrdinalIgnoreCase);

        _entries[(tenantId, normalized)] = new ModuleEntry(
            status,
            featureSet,
            limits ?? new Dictionary<string, decimal>(StringComparer.Ordinal),
            source,
            startsOn,
            endsOn);

        _versions.AddOrUpdate(tenantId, 2, (_, v) => v + 1);
    }

    public Task<EffectiveEntitlementStatus> GetModuleStatusAsync(
        Guid tenantId,
        string moduleCode,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(moduleCode))
        {
            return Task.FromResult(EffectiveEntitlementStatus.NotEnabled);
        }

        var normalized = moduleCode.Trim().ToLowerInvariant();
        if (FoundationModules.Contains(normalized))
        {
            return Task.FromResult(EffectiveEntitlementStatus.Active);
        }

        return _entries.TryGetValue((tenantId, normalized), out var entry)
            ? Task.FromResult(entry.Status)
            : Task.FromResult(EffectiveEntitlementStatus.NotEnabled);
    }

    public async Task<bool> IsEnabledAsync(
        Guid tenantId,
        string moduleCode,
        string? featureCode = null,
        CancellationToken cancellationToken = default)
    {
        var status = await GetModuleStatusAsync(tenantId, moduleCode, cancellationToken).ConfigureAwait(false);
        if (status is not (EffectiveEntitlementStatus.Active or EffectiveEntitlementStatus.Trial))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(featureCode))
        {
            return true;
        }

        var normalizedModule = moduleCode.Trim().ToLowerInvariant();
        if (!_entries.TryGetValue((tenantId, normalizedModule), out var entry))
        {
            return false;
        }

        return entry.Features.Contains(featureCode.Trim().ToLowerInvariant());
    }

    public Task<EntitlementSnapshotDto> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var plan = _plans.GetValueOrDefault(tenantId, "starter");
        var version = _versions.GetValueOrDefault(tenantId, 1L);

        var modules = new List<ModuleEntitlementDto>();
        foreach (var foundation in FoundationModules.OrderBy(c => c, StringComparer.Ordinal))
        {
            modules.Add(new ModuleEntitlementDto(
                ModuleCode: foundation,
                SectionCode: "foundation",
                Kind: ModuleKind.Foundation,
                StoredStatus: EntitlementStatus.Active,
                EffectiveStatus: EffectiveEntitlementStatus.Active,
                Source: EntitlementSource.Plan,
                PlanCode: plan,
                StartsOn: null,
                EndsOn: null,
                Features: [],
                Limits: new Dictionary<string, decimal>(StringComparer.Ordinal)));
        }

        foreach (var kv in _entries
                     .Where(e => e.Key.TenantId == tenantId && !FoundationModules.Contains(e.Key.ModuleCode))
                     .OrderBy(e => e.Key.ModuleCode, StringComparer.Ordinal))
        {
            var entry = kv.Value;
            modules.Add(new ModuleEntitlementDto(
                ModuleCode: kv.Key.ModuleCode,
                SectionCode: "module",
                Kind: ModuleKind.Module,
                StoredStatus: ToStoredStatus(entry.Status),
                EffectiveStatus: entry.Status,
                Source: entry.Source,
                PlanCode: plan,
                StartsOn: entry.StartsOn,
                EndsOn: entry.EndsOn,
                Features: entry.Features.OrderBy(f => f, StringComparer.Ordinal).ToArray(),
                Limits: entry.Limits));
        }

        var snapshot = new EntitlementSnapshotDto(
            TenantId: tenantId,
            PlanCode: plan,
            Version: version,
            EvaluatedOn: DateOnly.FromDateTime(DateTime.UtcNow),
            Sections: [],
            Modules: modules);

        return Task.FromResult(snapshot);
    }

    public Task<LimitCheckResultDto> CheckLimitAsync(
        Guid tenantId,
        string metric,
        decimal currentUsage,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(metric))
        {
            return Task.FromResult(new LimitCheckResultDto(
                metric ?? string.Empty,
                currentUsage,
                null,
                LimitCheckStatus.Unavailable,
                null));
        }

        var normalizedMetric = metric.Trim().ToLowerInvariant();
        decimal? effectiveLimit = null;

        if (_tenantLimits.TryGetValue((tenantId, normalizedMetric), out var tenantLimit))
        {
            effectiveLimit = tenantLimit;
        }
        else
        {
            foreach (var kv in _entries.Where(e => e.Key.TenantId == tenantId))
            {
                if (kv.Value.Status is EffectiveEntitlementStatus.NotEnabled or EffectiveEntitlementStatus.Suspended)
                {
                    continue;
                }

                foreach (var lim in kv.Value.Limits)
                {
                    if (string.Equals(lim.Key, normalizedMetric, StringComparison.OrdinalIgnoreCase))
                    {
                        effectiveLimit = effectiveLimit.HasValue
                            ? Math.Max(effectiveLimit.Value, lim.Value)
                            : lim.Value;
                    }
                }
            }
        }

        return Task.FromResult(EvaluateLimit(normalizedMetric, currentUsage, effectiveLimit));
    }

    public static LimitCheckResultDto EvaluateLimit(string metric, decimal currentUsage, decimal? limit)
    {
        if (!limit.HasValue)
        {
            return new LimitCheckResultDto(metric, currentUsage, null, LimitCheckStatus.Allowed, null);
        }

        if (limit.Value <= 0m)
        {
            return new LimitCheckResultDto(
                metric,
                currentUsage,
                limit.Value,
                currentUsage >= limit.Value ? LimitCheckStatus.Exceeded : LimitCheckStatus.Allowed,
                limit.Value == 0m ? 100m : null);
        }

        var utilization = Math.Round((currentUsage / limit.Value) * 100m, 2, MidpointRounding.AwayFromZero);
        var status = currentUsage >= limit.Value
            ? LimitCheckStatus.Exceeded
            : currentUsage * 100m >= limit.Value * 80m
                ? LimitCheckStatus.Warning
                : LimitCheckStatus.Allowed;

        return new LimitCheckResultDto(metric, currentUsage, limit.Value, status, utilization);
    }

    public void InvalidateTenantCache(Guid tenantId)
    {
        if (tenantId != Guid.Empty)
        {
            InvalidationCount++;
        }
    }

    private static EntitlementStatus? ToStoredStatus(EffectiveEntitlementStatus effective) => effective switch
    {
        EffectiveEntitlementStatus.Trial => EntitlementStatus.Trial,
        EffectiveEntitlementStatus.Active => EntitlementStatus.Active,
        EffectiveEntitlementStatus.ReadOnly => EntitlementStatus.ReadOnly,
        EffectiveEntitlementStatus.Suspended => EntitlementStatus.Suspended,
        _ => null
    };
}
