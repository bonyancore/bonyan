using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Operators;

public sealed class OperatorCatalogService(
    PlatformDbContext db,
    IEntitlementManagementService entitlementManagement,
    ITenantSetter tenantSetter,
    IAuditLog auditLog,
    IClock clock,
    IServiceScopeFactory? scopeFactory = null)
    : IOperatorCatalogService
{
    public async Task<OperatorCatalogDto> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        var sections = await db.SectionCatalog
            .AsNoTracking()
            .OrderBy(s => s.SortOrder)
            .Select(s => new SectionCatalogDto(s.Code, s.NameAr, s.NameEn, s.SortOrder))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var modules = await db.ModuleCatalog
            .AsNoTracking()
            .OrderBy(m => m.Code)
            .Select(m => new ModuleCatalogDto(
                m.Code,
                m.SectionCode,
                m.NameAr,
                m.NameEn,
                m.Kind,
                m.DependsOn,
                m.Features,
                m.Release,
                m.IsSellable))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new OperatorCatalogDto(sections, modules);
    }

    public async Task<IReadOnlyList<PlanDto>> ListOperatorPlansAsync(CancellationToken cancellationToken = default)
    {
        var plans = await db.Plans
            .AsNoTracking()
            .OrderBy(p => p.TierRank)
            .ThenBy(p => p.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var defaults = await db.PlanModuleDefaults
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return plans.Select(p => MapPlanDto(
            p,
            defaults.Where(d => string.Equals(d.PlanCode, p.Code, StringComparison.OrdinalIgnoreCase))))
            .ToList();
    }

    public async Task<IReadOnlyList<PublicPlanDto>> ListPublicPlansAsync(CancellationToken cancellationToken = default)
    {
        var plans = await db.Plans
            .AsNoTracking()
            .Where(p => p.IsAvailableForNewSubscriptions)
            .OrderBy(p => p.TierRank)
            .ThenBy(p => p.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var defaults = await db.PlanModuleDefaults
            .AsNoTracking()
            .Where(d => d.Included)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return plans.Select(p => new PublicPlanDto(
            p.Code,
            p.NameAr,
            p.NameEn,
            p.TierRank,
            defaults
                .Where(d => string.Equals(d.PlanCode, p.Code, StringComparison.OrdinalIgnoreCase))
                .OrderBy(d => d.ModuleCode, StringComparer.Ordinal)
                .Select(d => new PlanModuleDefaultDto(d.ModuleCode, d.Included, ParseLimits(d.LimitsJson)))
                .ToList()))
            .ToList();
    }

    public async Task<Result<PlanDto>> CreatePlanAsync(
        CreatePlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = request.Code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedCode))
        {
            return Result.Failure<PlanDto>(Error.Validation(PlatformErrorCodes.ValidationFailed, "Plan code is required."));
        }

        var exists = await db.Plans
            .AsNoTracking()
            .AnyAsync(p => p.Code == normalizedCode, cancellationToken)
            .ConfigureAwait(false);

        if (exists)
        {
            return Result.Failure<PlanDto>(
                Error.Conflict(PlatformErrorCodes.PlanCodeTaken, PlatformErrorCodes.English(PlatformErrorCodes.PlanCodeTaken)));
        }

        var knownModules = await db.ModuleCatalog
            .AsNoTracking()
            .Select(m => m.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var knownSet = knownModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in request.Modules ?? [])
        {
            if (!knownSet.Contains(mod.ModuleCode))
            {
                return Result.Failure<PlanDto>(
                    Error.Validation(PlatformErrorCodes.ValidationFailed, $"Unknown module code '{mod.ModuleCode}'."));
            }
        }

        var now = clock.UtcNow;
        var plan = PlatformPlan.Create(
            normalizedCode,
            request.NameAr,
            request.NameEn,
            request.TierRank,
            request.IsAvailableForNewSubscriptions,
            now);

        var defaults = (request.Modules ?? [])
            .GroupBy(m => m.ModuleCode.Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .Select(m => PlanModuleDefault.Create(
                plan.Code,
                m.ModuleCode,
                m.Included,
                SerializeLimits(m.Limits)))
            .ToList();

        using var auditScope = tenantSetter.BeginScope(TenantId.From(ControlPlaneAuditTenantId));
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        db.Plans.Add(plan);
        db.PlanModuleDefaults.AddRange(defaults);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await WriteGlobalOperatorAuditAsync(
            tx,
            operatorId,
            "plan",
            "plan.created",
            null,
            new { plan.Code, plan.TierRank, plan.IsAvailableForNewSubscriptions },
            "Created subscription plan",
            cancellationToken).ConfigureAwait(false);

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(MapPlanDto(plan, defaults));
    }

    public async Task<Result<PlanDto>> UpdatePlanAsync(
        string planCode,
        UpdatePlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = planCode?.Trim().ToLowerInvariant() ?? string.Empty;
        var plan = await db.Plans
            .FirstOrDefaultAsync(p => p.Code == normalizedCode, cancellationToken)
            .ConfigureAwait(false);

        if (plan is null)
        {
            return Result.Failure<PlanDto>(
                Error.NotFound(PlatformErrorCodes.PlanNotFound, PlatformErrorCodes.English(PlatformErrorCodes.PlanNotFound)));
        }

        var knownModules = await db.ModuleCatalog
            .AsNoTracking()
            .Select(m => m.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var knownSet = knownModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in request.Modules ?? [])
        {
            if (!knownSet.Contains(mod.ModuleCode))
            {
                return Result.Failure<PlanDto>(
                    Error.Validation(PlatformErrorCodes.ValidationFailed, $"Unknown module code '{mod.ModuleCode}'."));
            }
        }

        var existingDefaults = await db.PlanModuleDefaults
            .Where(d => d.PlanCode == plan.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var newlyAddedModules = new List<PlanModuleDefault>();
        var incomingByModule = (request.Modules ?? [])
            .GroupBy(m => m.ModuleCode.Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

        using (tenantSetter.BeginScope(TenantId.From(ControlPlaneAuditTenantId)))
        await using (var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            plan.Update(
                request.NameAr,
                request.NameEn,
                request.TierRank,
                request.IsAvailableForNewSubscriptions,
                clock.UtcNow);

            // Update existing defaults: removed modules become Included=false for new subscribers,
            // but existing subscriber entitlements are NEVER revoked.
            foreach (var existing in existingDefaults)
            {
                if (incomingByModule.TryGetValue(existing.ModuleCode, out var updated))
                {
                    var wasIncluded = existing.Included;
                    existing.Update(updated.Included, SerializeLimits(updated.Limits));
                    if (!wasIncluded && updated.Included)
                    {
                        newlyAddedModules.Add(existing);
                    }
                }
                else
                {
                    existing.Update(false, existing.LimitsJson);
                }
            }

            foreach (var kv in incomingByModule)
            {
                if (existingDefaults.All(e => !string.Equals(e.ModuleCode, kv.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    var created = PlanModuleDefault.Create(
                        plan.Code,
                        kv.Key,
                        kv.Value.Included,
                        SerializeLimits(kv.Value.Limits));
                    db.PlanModuleDefaults.Add(created);
                    existingDefaults.Add(created);
                    if (created.Included)
                    {
                        newlyAddedModules.Add(created);
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await WriteGlobalOperatorAuditAsync(
                tx,
                operatorId,
                "plan",
                "plan.updated",
                null,
                new
                {
                    plan.Code,
                    plan.TierRank,
                    plan.IsAvailableForNewSubscriptions,
                    AddedModules = newlyAddedModules.Select(m => m.ModuleCode).ToArray()
                },
                "Updated subscription plan",
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        // Propagation rule (Issue 7): Added modules reach existing subscribers on this plan
        // in dependency order, skipping any tenant that already holds a Manual override.
        if (newlyAddedModules.Count > 0)
        {
            var catalogModules = await db.ModuleCatalog
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            var orderedAddedModules = OrderByDependencies(
                    newlyAddedModules,
                    d => d.ModuleCode,
                    catalogModules)
                .ToList();

            var subscribers = await db.Tenants
                .AsNoTracking()
                .Where(t => t.PlanCode == plan.Code && (t.Status == "active" || t.Status == "trial"))
                .Select(t => new { t.Id, t.TimeZone })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var sub in subscribers)
            {
                var tenantIdVo = TenantId.From(sub.Id);
                using var scope = tenantSetter.BeginScope(tenantIdVo);
                var today = OperatorCatalogService.TodayForTimeZone(clock, sub.TimeZone);

                var existingEntitlements = await db.TenantModuleEntitlements
                    .AsNoTracking()
                    .Where(e => e.TenantId == tenantIdVo)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                foreach (var added in orderedAddedModules)
                {
                    var existing = existingEntitlements.FirstOrDefault(
                        e => string.Equals(e.ModuleCode, added.ModuleCode, StringComparison.OrdinalIgnoreCase));

                    if (existing is { Source: EntitlementSource.Manual })
                    {
                        continue;
                    }

                    var cmd = new GrantOrUpdateEntitlementCommand(
                        TenantId: sub.Id,
                        ModuleCode: added.ModuleCode,
                        Source: EntitlementSource.Plan,
                        PlanCode: plan.Code,
                        Status: EntitlementStatus.Active,
                        StartsOn: today,
                        EndsOn: null,
                        LimitsOverrideJson: added.LimitsJson,
                        Reason: $"Plan '{plan.Code}' added module '{added.ModuleCode}'",
                        ChangedByOperatorId: operatorId);

                    Result<EntitlementMutationResult> grantResult;
                    if (scopeFactory is not null)
                    {
                        await using var entScope = scopeFactory.CreateAsyncScope();
                        var scopedEnt = entScope.ServiceProvider.GetRequiredService<IEntitlementManagementService>();
                        grantResult = await scopedEnt.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        grantResult = await entitlementManagement.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
                    }

                    if (grantResult.IsFailure)
                    {
                        return Result.Failure<PlanDto>(grantResult.Error);
                    }
                }
            }
        }

        return Result.Success(MapPlanDto(plan, existingDefaults));
    }

    // Dedicated non-empty sentinel stream ID for global control-plane audit entries (PostgresAuditLog forbids Guid.Empty).
    private static readonly Guid ControlPlaneAuditTenantId = new("00000000-0000-0000-0000-000000000001");

    private async Task WriteGlobalOperatorAuditAsync(
        IDbContextTransaction tx,
        Guid operatorId,
        string entityType,
        string action,
        object? before,
        object? after,
        string reason,
        CancellationToken cancellationToken)
    {
        var conn = db.Database.GetDbConnection();
        var dbTx = tx.GetDbTransaction();

        await auditLog.WriteAsync(conn, dbTx, new AuditEntry(
            TenantId: ControlPlaneAuditTenantId,
            UserId: operatorId,
            EntityType: entityType,
            EntityId: null,
            Action: action,
            Before: before is null ? null : JsonSerializer.Serialize(before),
            After: after is null ? null : JsonSerializer.Serialize(after),
            Reason: reason,
            ActorType: "operator"), cancellationToken).ConfigureAwait(false);
    }

    private static PlanDto MapPlanDto(PlatformPlan plan, IEnumerable<PlanModuleDefault> defaults) =>
        new(
            plan.Code,
            plan.NameAr,
            plan.NameEn,
            plan.TierRank,
            plan.IsAvailableForNewSubscriptions,
            defaults
                .OrderBy(d => d.ModuleCode, StringComparer.Ordinal)
                .Select(d => new PlanModuleDefaultDto(d.ModuleCode, d.Included, ParseLimits(d.LimitsJson)))
                .ToList());

    internal static IReadOnlyList<T> OrderByDependencies<T>(
        IEnumerable<T> items,
        Func<T, string> getModuleCode,
        IReadOnlyList<ModuleCatalogItem> catalog)
    {
        var byCode = catalog.ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);
        var itemList = items.ToList();
        var itemCodes = itemList.Select(getModuleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<T>(itemList.Count);
        var itemsByCode = itemList.ToDictionary(getModuleCode, StringComparer.OrdinalIgnoreCase);

        void Visit(string code)
        {
            if (!visited.Add(code))
            {
                return;
            }

            if (byCode.TryGetValue(code, out var mod))
            {
                foreach (var dep in mod.DependsOn.OrderBy(d => d, StringComparer.Ordinal))
                {
                    if (itemCodes.Contains(dep))
                    {
                        Visit(dep);
                    }
                }
            }

            if (itemsByCode.TryGetValue(code, out var item))
            {
                result.Add(item);
            }
        }

        foreach (var code in itemList.Select(getModuleCode).OrderBy(c => c, StringComparer.Ordinal))
        {
            Visit(code);
        }

        return result;
    }

    internal static DateOnly TodayForTimeZone(IClock clock, string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        }

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, tz).DateTime);
        }
        catch (TimeZoneNotFoundException)
        {
            return DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        }
    }

    internal static string SerializeLimits(IReadOnlyDictionary<string, decimal>? limits) =>
        limits is null || limits.Count == 0
            ? PlanModuleDefault.EmptyLimitsJson
            : JsonSerializer.Serialize(limits);

    internal static IReadOnlyDictionary<string, decimal> ParseLimits(string? limitsJson)
    {
        if (string.IsNullOrWhiteSpace(limitsJson) || limitsJson == "{}")
        {
            return new Dictionary<string, decimal>();
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, decimal>>(limitsJson)
                ?? new Dictionary<string, decimal>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, decimal>();
        }
    }
}
