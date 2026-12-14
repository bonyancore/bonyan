using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class SeedService(CoreDbContext db, IClock clock, ITenantContext tenantContext) : ISeedService
{
    // Dependency order: each set refers to the ones before it.
    private static readonly string[] SeedNames = ["units", "trades", "cost_codes", "trade_templates"];

    private sealed class Counts
    {
        public int Inserted { get; set; }
        public int Updated { get; set; }
        public int Skipped { get; set; }
    }

    public async Task<Result<IReadOnlyList<SeedRunResult>>> RunAsync(
        Guid actorId, string? seedName = null, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<SeedRunResult>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        // A single set also runs the sets it depends on.
        var last = string.IsNullOrWhiteSpace(seedName)
            ? SeedNames.Length - 1
            : Array.IndexOf(SeedNames, seedName.Trim());
        if (last < 0)
        {
            return Result.Failure<IReadOnlyList<SeedRunResult>>(Error.Validation(
                CoreErrorCodes.SeedNameUnknown, "Unknown seed name. Use: " + string.Join(", ", SeedNames) + "."));
        }

        var tenantId = tenantContext.Current;
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        // Two runs for the same tenant would insert the same rows twice.
        if (db.Database.IsNpgsql())
        {
            var key = "core.seed:" + tenantId.Value;
            await db.Database
                .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))", ct)
                .ConfigureAwait(false);
        }

        var results = new List<SeedRunResult>();
        for (var i = 0; i <= last; i++)
        {
            var counts = new Counts();
            await (i switch
            {
                0 => SeedUnitsAsync(tenantId, actorId, counts, ct),
                1 => SeedTradesAsync(tenantId, actorId, counts, ct),
                2 => SeedCostCodesAsync(tenantId, actorId, counts, ct),
                _ => SeedTemplatesAsync(tenantId, actorId, counts, ct)
            }).ConfigureAwait(false);

            db.SeedRuns.Add(SeedRun.Create(
                Guid.CreateVersion7(), tenantId, SeedNames[i], SeedCatalog.Version, clock.UtcNow, actorId,
                counts.Inserted, counts.Updated, counts.Skipped));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            results.Add(new SeedRunResult(
                SeedNames[i], SeedCatalog.Version, counts.Inserted, counts.Updated, counts.Skipped));
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<SeedRunResult>>(results);
    }

    private async Task SeedUnitsAsync(TenantId tenantId, Guid actorId, Counts counts, CancellationToken ct)
    {
        var existing = (await db.Units.Select(u => u.Code).ToListAsync(ct).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);

        // Base units first, so a derived unit always finds its base.
        var order = 0;
        foreach (var seed in SeedCatalog.Units.OrderBy(u => u.BaseUnitCode is null ? 0 : 1))
        {
            order++;
            if (existing.Contains(seed.Code))
            {
                continue; // System units are immutable; a unit the tenant added itself is theirs.
            }

            var unit = Unit.Create(
                Guid.CreateVersion7(), tenantId, seed.Code, seed.NameAr, seed.NameEn, seed.Dimension, order,
                baseUnitCode: seed.BaseUnitCode, toBaseFactor: seed.ToBaseFactor, isSystem: true);
            db.Units.Add(Stamp(unit, actorId));
            counts.Inserted++;
        }
    }

    private async Task SeedTradesAsync(TenantId tenantId, Guid actorId, Counts counts, CancellationToken ct)
    {
        var existing = await db.Trades.ToDictionaryAsync(t => t.Code, StringComparer.Ordinal, ct).ConfigureAwait(false);
        var activities = await db.TradeDefaultActivities
            .ToDictionaryAsync(a => (a.TradeId, a.SortOrder), ct)
            .ConfigureAwait(false);

        var order = 0;
        foreach (var seed in SeedCatalog.Trades)
        {
            order++;
            var seedKey = "trade:" + seed.Code;
            if (!existing.TryGetValue(seed.Code, out var trade))
            {
                trade = Trade.Create(
                    Guid.CreateVersion7(), tenantId, seed.Code, seed.NameAr, seed.NameEn, seed.UnitCode,
                    seed.Method, order, seed.SecondaryUnitCode, seed.IsOptional, seedKey, seed.IsTimeRelated);
                db.Trades.Add(Stamp(trade, actorId));
                counts.Inserted++;
            }
            else if (trade.SeedKey != seedKey || trade.IsCustomized)
            {
                counts.Skipped++;
            }
            else if (trade.ApplySeed(seed.NameAr, seed.NameEn, seed.Method, seed.IsTimeRelated, order))
            {
                Touch(trade, actorId);
                counts.Updated++;
            }

            if (!SeedCatalog.TradeActivities.TryGetValue(seed.Code, out var activitySeeds))
            {
                continue;
            }

            var activityOrder = 0;
            foreach (var seedActivity in activitySeeds)
            {
                activityOrder++;
                if (!activities.TryGetValue((trade.Id, activityOrder), out var activity))
                {
                    activity = TradeDefaultActivity.Create(
                        Guid.CreateVersion7(), tenantId, trade.Id, activityOrder, seedActivity.NameAr,
                        seedActivity.NameEn, seedActivity.UnitCode, seedActivity.DurationDays);
                    db.TradeDefaultActivities.Add(Stamp(activity, actorId));
                    activities.Add((trade.Id, activityOrder), activity);
                    counts.Inserted++;
                }
                else if (activity.ApplySeed(
                             seedActivity.NameAr, seedActivity.NameEn, seedActivity.UnitCode, seedActivity.DurationDays))
                {
                    Touch(activity, actorId);
                    counts.Updated++;
                }
            }
        }
    }

    // Level 1 is the trade, level 2 the category, level 3 the postable leaf (07, 07.M, 07.M.010).
    private async Task SeedCostCodesAsync(TenantId tenantId, Guid actorId, Counts counts, CancellationToken ct)
    {
        var existing = await db.CostCodes.ToDictionaryAsync(c => c.Code, StringComparer.Ordinal, ct).ConfigureAwait(false);
        var trades = await db.Trades.AsNoTracking()
            .ToDictionaryAsync(t => t.Code, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);

        foreach (var seed in SeedCatalog.Trades)
        {
            var tradeId = trades[seed.Code].Id;
            var root = Upsert(seed.Code, seed.NameAr, seed.NameEn, null, null, int.Parse(
                seed.Code, System.Globalization.CultureInfo.InvariantCulture), tradeId);
            if (root is null)
            {
                continue;
            }

            var leaves = seed.CostCodes.Any(c => c.Suffix == SeedCatalog.Miscellaneous.Suffix)
                ? seed.CostCodes
                : [.. seed.CostCodes, SeedCatalog.Miscellaneous];

            var categoryOrder = 0;
            foreach (var group in leaves.GroupBy(c => c.Suffix[0]))
            {
                var category = SeedCatalog.Categories[group.Key];
                var node = Upsert(
                    $"{seed.Code}.{group.Key}", category.NameAr, category.NameEn, root, null, ++categoryOrder, tradeId);
                if (node is null)
                {
                    continue;
                }

                var leafOrder = 0;
                foreach (var leaf in group)
                {
                    Upsert($"{seed.Code}.{leaf.Suffix}", leaf.NameAr, leaf.NameEn, node, category.Category,
                        ++leafOrder, tradeId);
                }
            }
        }

        // Returns the node to hang children on, or null when the tenant's own tree is in the way.
        CostCode? Upsert(
            string code, string nameAr, string nameEn, CostCode? parent, string? category, int sortOrder, Guid tradeId)
        {
            var seedKey = "cost_code:" + code;
            if (existing.TryGetValue(code, out var current))
            {
                if (current.SeedKey != seedKey || current.IsCustomized)
                {
                    counts.Skipped++;
                }
                else if (current.ApplySeed(nameAr, nameEn, sortOrder))
                {
                    Touch(current, actorId);
                    counts.Updated++;
                }

                // A postable code of the tenant's own cannot take children.
                return current.IsPostable && category is null ? null : current;
            }

            var created = CostCode.Create(
                Guid.CreateVersion7(), tenantId, code, nameAr, nameEn,
                level: parent is null ? 1 : parent.Level + 1,
                path: code, // the dotted code already is the full path
                sortOrder: sortOrder,
                isPostable: category is not null,
                parentId: parent?.Id,
                category: category,
                tradeId: tradeId,
                seedKey: seedKey);
            db.CostCodes.Add(Stamp(created, actorId));
            existing.Add(code, created);
            counts.Inserted++;
            return created;
        }
    }

    private async Task SeedTemplatesAsync(TenantId tenantId, Guid actorId, Counts counts, CancellationToken ct)
    {
        var templates = await db.TradeTemplates
            .ToDictionaryAsync(t => t.Code, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
        var trades = await db.Trades.AsNoTracking()
            .ToDictionaryAsync(t => t.Code, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
        var items = await db.TradeTemplateItems
            .ToDictionaryAsync(i => (i.TemplateId, i.TradeId), ct)
            .ConfigureAwait(false);

        foreach (var seed in SeedCatalog.Templates)
        {
            var seedKey = "template:" + seed.Code;
            if (!templates.TryGetValue(seed.Code, out var template))
            {
                template = TradeTemplate.Create(
                    Guid.CreateVersion7(), tenantId, seed.Code, seed.NameAr, seed.NameEn, seed.ProjectType,
                    isSystem: true, seedKey: seedKey);
                db.TradeTemplates.Add(Stamp(template, actorId));
                counts.Inserted++;
            }
            else if (template.SeedKey != seedKey || template.IsCustomized)
            {
                counts.Skipped++;
                continue;
            }
            else if (template.ApplySeed(seed.NameAr, seed.NameEn, seed.ProjectType))
            {
                Touch(template, actorId);
                counts.Updated++;
            }

            var order = 0;
            foreach (var seedItem in seed.Items)
            {
                order++;
                var tradeId = trades[seedItem.TradeCode].Id;
                if (!items.TryGetValue((template.Id, tradeId), out var item))
                {
                    item = TradeTemplateItem.Create(
                        Guid.CreateVersion7(), tenantId, template.Id, tradeId, seedItem.Scope, order,
                        seedItem.IncludeByDefault);
                    db.TradeTemplateItems.Add(Stamp(item, actorId));
                    counts.Inserted++;
                }
                else if (item.ApplySeed(seedItem.Scope, seedItem.IncludeByDefault, order))
                {
                    Touch(item, actorId);
                    counts.Updated++;
                }
            }
        }
    }

    private T Stamp<T>(T entity, Guid actorId)
        where T : IAuditableEntity
    {
        entity.CreatedAt = clock.UtcNow.UtcDateTime;
        entity.CreatedBy = actorId;
        Touch(entity, actorId);
        return entity;
    }

    private void Touch(IAuditableEntity entity, Guid actorId)
    {
        entity.UpdatedAt = clock.UtcNow.UtcDateTime;
        entity.UpdatedBy = actorId;
    }
}
