using System.Globalization;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Core.Domain.Parties;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Core.Infrastructure.Application;

/// <summary>Edit, merge (BR-COR-36), substitutes and text matching (BR-COR-37).</summary>
internal sealed partial class MaterialService
{
    /// <summary>Bumped whenever the scoring below changes.</summary>
    private const int MatchVersion = 1;

    /// <summary>Trigram similarity of search_text from which a new material is reported as a likely duplicate.</summary>
    private const double DuplicateThreshold = 0.6;

    private static readonly TimeSpan MergeUndoWindow = TimeSpan.FromDays(90);

    // ------------------------------------------------------------------ edit
    public async Task<Result<MaterialDetail>> UpdateAsync(
        Guid id, Guid actorId, UpdateMaterialRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialDetail>();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var material = await db.Materials.SingleOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (material is null) return MaterialNotFound<MaterialDetail>();
        if (VersionMismatch(material.RowVersion, expectedRowVersion, out var mismatch))
            return Result.Failure<MaterialDetail>(mismatch);

        var refError = await ValidateReferencesAsync(
            request.DefaultPurchaseUnitCode, null, request.DefaultCostCodeId, ct).ConfigureAwait(false);
        if (refError is not null) return Result.Failure<MaterialDetail>(refError);

        var attributes = await db.MaterialCategoryAttributes.AsNoTracking()
            .Where(a => a.CategoryId == material.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        var specsError = ValidateSpecs(request.Specs, attributes);
        if (specsError is not null) return Result.Failure<MaterialDetail>(specsError);

        try
        {
            var changed = material.UpdateDetails(
                request.NameAr, request.NameEn, request.SpecTextAr, request.SpecTextEn, request.StandardRef,
                request.Specs, request.DefaultPurchaseUnitCode, request.DefaultCostCodeId,
                request.ValidityDaysOverride,
                MaterialNormalization.BuildSearchText(
                    request.NameAr ?? "", request.NameEn ?? "", request.SpecTextAr, request.SpecTextEn));

            if (changed.Count > 0)
            {
                material.UpdatedAt = clock.UtcNow.UtcDateTime;
                material.UpdatedBy = actorId;
                await PublishUpdatedAsync(material, [.. changed], actorId, ct).ConfigureAwait(false);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<MaterialDetail>(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialDetail>(ConcurrencyError());
        }

        db.ChangeTracker.Clear();
        return await LoadDetailAsync(id, ct).ConfigureAwait(false);
    }

    private async Task PublishUpdatedAsync(Material material, string[] changed, Guid? actorId, CancellationToken ct)
    {
        var categoryValidity = await db.MaterialCategories.AsNoTracking()
            .Where(c => c.Id == material.CategoryId).Select(c => c.ValidityDays).SingleAsync(ct).ConfigureAwait(false);
        outbox.Publish(new MaterialUpdatedV1(
            material.Id, changed, material.Status.ToDbValue(),
            material.ValidityDaysOverride ?? categoryValidity), actorId: actorId);
    }

    // ----------------------------------------------------------------- merge
    public async Task<Result<MaterialDetail>> MergeAsync(
        Guid id, Guid actorId, MergeMaterialRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialDetail>();
        if (string.IsNullOrWhiteSpace(request.Reason)) return MergeInvalid("A merge reason is required.");
        if (id == request.TargetMaterialId) return MergeInvalid("A material cannot be merged into itself.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var from = await db.Materials.SingleOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        var to = await db.Materials.SingleOrDefaultAsync(m => m.Id == request.TargetMaterialId, ct).ConfigureAwait(false);
        if (from is null || to is null) return MaterialNotFound<MaterialDetail>();

        if (from.Status is not (MaterialStatus.Active or MaterialStatus.Inactive))
            return MergeInvalid("Only an active or inactive material can be merged.");
        if (to.Status != MaterialStatus.Active) return MergeInvalid("The target material must be active.");

        // BR-COR-36: same unit dimension, or a conversion between the two base units.
        var dimensions = await db.Units.AsNoTracking()
            .Where(u => u.Code == from.BaseUnitCode || u.Code == to.BaseUnitCode)
            .Select(u => u.Dimension).Distinct().CountAsync(ct).ConfigureAwait(false);
        if (dimensions > 1)
        {
            var converted = await units.ConvertAsync(1m, from.BaseUnitCode, to.BaseUnitCode, from.Id, ct)
                .ConfigureAwait(false);
            if (converted.IsFailure) return MergeInvalid("The base units cannot be converted into each other.");
        }

        var now = clock.UtcNow;

        // Aliases follow the material; the normalised text is unique per scope, so none can collide.
        var aliases = await db.MaterialAliases.Where(a => a.MaterialId == from.Id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var alias in aliases) alias.MoveTo(to.Id);

        var fromStatus = from.Status.ToDbValue();

        // The old names and code keep finding the surviving material.
        var added = new List<Guid>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in new[] { from.NameAr, from.NameEn, from.Code })
        {
            var normalized = MaterialNormalization.Normalize(text);
            if (normalized.Length == 0 || !seen.Add(normalized)) continue;
            if (await db.MaterialAliases.AnyAsync(a => a.NormalizedAlias == normalized && a.SupplierPartyId == null, ct)
                    .ConfigureAwait(false))
                continue;

            var alias = MaterialAlias.Create(Guid.CreateVersion7(), tenant.Current, to.Id, text, normalized);
            alias.CreatedBy = actorId;
            alias.UpdatedBy = actorId;
            db.MaterialAliases.Add(alias);
            added.Add(alias.Id);
        }

        // Substitutes are re-pointed; self pairs and pairs the target already has are dropped.
        var pairs = await db.MaterialAlternatives
            .Where(a => a.MaterialId == from.Id || a.AlternativeMaterialId == from.Id
                        || a.MaterialId == to.Id || a.AlternativeMaterialId == to.Id)
            .ToListAsync(ct).ConfigureAwait(false);
        var moved = pairs.Where(a => a.MaterialId == from.Id || a.AlternativeMaterialId == from.Id).ToList();
        var known = pairs.Except(moved).Select(a => (a.MaterialId, a.AlternativeMaterialId)).ToHashSet();
        var createdPairs = new List<Guid>();
        foreach (var pair in moved)
        {
            db.MaterialAlternatives.Remove(pair);
            var other = pair.MaterialId == from.Id ? pair.AlternativeMaterialId : pair.MaterialId;
            if (other == to.Id || !known.Add(MaterialAlternative.Order(to.Id, other))) continue;

            var replacement = MaterialAlternative.Create(Guid.CreateVersion7(), tenant.Current, to.Id, other, pair.Note);
            replacement.CreatedBy = actorId;
            replacement.UpdatedBy = actorId;
            db.MaterialAlternatives.Add(replacement);
            createdPairs.Add(replacement.Id);
        }

        var earlier = await db.Materials.Where(m => m.MergedIntoId == from.Id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var material in earlier) material.RedirectMergedTo(to.Id);

        from.MarkMerged(to.Id);
        from.UpdatedAt = now.UtcDateTime;
        from.UpdatedBy = actorId;

        var counts = new Dictionary<string, int>
        {
            ["core.material_aliases"] = aliases.Count,
            ["core.material_aliases_added"] = added.Count,
            ["core.material_alternatives"] = createdPairs.Count,
            ["core.materials.merged_into_id"] = earlier.Count
        };
        var logId = Guid.CreateVersion7();
        var context = new MaterialMergeContext(
            logId, from.Id, to.Id, db.Database.GetDbConnection(), tx.GetDbTransaction());
        foreach (var participant in _participants)
            counts[participant.Module] = await participant.RepointAsync(context, ct).ConfigureAwait(false);

        var log = MergeLog.Create(
            logId, tenant.Current.Value, "material", from.Id, to.Id,
            actorId, now, request.Reason, JsonSerializer.Serialize(counts), now + MergeUndoWindow);
        db.MergeLogs.Add(log);
        db.MaterialMergeJournal.Add(MaterialMergeJournal.Create(logId, tenant.Current, JsonSerializer.Serialize(
            new MergeSnapshot(
                fromStatus,
                aliases.Select(a => a.Id).ToArray(),
                added.ToArray(),
                createdPairs.ToArray(),
                moved.Select(p => new PairBefore(p.MaterialId, p.AlternativeMaterialId, p.Note)).ToArray(),
                earlier.Select(m => m.Id).ToArray()))));
        outbox.Publish(new MaterialMergedV1(from.Id, to.Id, log.Id), actorId: actorId);

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialDetail>(ConcurrencyError());
        }

        db.ChangeTracker.Clear();
        var detail = await LoadDetailAsync(to.Id, ct).ConfigureAwait(false);
        return detail.IsSuccess ? Result.Success(detail.Value with { MergeLogId = log.Id }) : detail;
    }

    // ------------------------------------------------------------------ undo
    public async Task<Result<MaterialDetail>> UndoMergeAsync(
        Guid mergeLogId, Guid actorId, UndoMaterialMergeRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialDetail>();
        if (string.IsNullOrWhiteSpace(request.Reason)) return MergeInvalid("An undo reason is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var log = await db.MergeLogs.AsNoTracking()
            .SingleOrDefaultAsync(l => l.Id == mergeLogId && l.EntityType == "material", ct).ConfigureAwait(false);
        if (log is null)
            return Result.Failure<MaterialDetail>(Error.NotFound(CoreErrorCodes.MaterialMergeNotFound, "Merge not found."));

        var now = clock.UtcNow;
        if (now > log.UndoUntil)
            return Fail<MaterialDetail>(CoreErrorCodes.MaterialMergeUndoExpired, "The undo period of this merge has ended.");

        var journal = await db.MaterialMergeJournal.AsNoTracking()
            .SingleOrDefaultAsync(j => j.MergeLogId == mergeLogId, ct).ConfigureAwait(false);
        var from = await db.Materials.SingleOrDefaultAsync(m => m.Id == log.FromId, ct).ConfigureAwait(false);
        var to = await db.Materials.SingleOrDefaultAsync(m => m.Id == log.ToId, ct).ConfigureAwait(false);
        if (journal is null || journal.UndoneAt is not null || from is null || to is null
            || from.MergedIntoId != to.Id || to.Status == MaterialStatus.Merged)
            return UndoUnavailable();

        // Claim the journal row first: a second undo running at the same time updates nothing.
        var claimed = await db.MaterialMergeJournal
            .Where(j => j.MergeLogId == mergeLogId && j.UndoneAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.UndoneAt, now)
                .SetProperty(j => j.UndoneBy, actorId)
                .SetProperty(j => j.UndoReason, request.Reason.Trim()), ct)
            .ConfigureAwait(false);
        if (claimed != 1) return UndoUnavailable();

        var snapshot = JsonSerializer.Deserialize<MergeSnapshot>(journal.Snapshot)!;

        db.MaterialAliases.RemoveRange(await db.MaterialAliases
            .Where(a => snapshot.AddedAliases.Contains(a.Id)).ToListAsync(ct).ConfigureAwait(false));
        foreach (var alias in await db.MaterialAliases
                     .Where(a => snapshot.MovedAliases.Contains(a.Id) && a.MaterialId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
            alias.MoveTo(from.Id);

        db.MaterialAlternatives.RemoveRange(await db.MaterialAlternatives
            .Where(a => snapshot.CreatedPairs.Contains(a.Id)).ToListAsync(ct).ConfigureAwait(false));
        foreach (var pair in snapshot.RemovedPairs)
        {
            if (await db.MaterialAlternatives.AnyAsync(
                    a => a.MaterialId == pair.First && a.AlternativeMaterialId == pair.Second, ct).ConfigureAwait(false))
                continue;

            var restored = MaterialAlternative.Create(
                Guid.CreateVersion7(), tenant.Current, pair.First, pair.Second, pair.Note);
            restored.CreatedBy = actorId;
            restored.UpdatedBy = actorId;
            db.MaterialAlternatives.Add(restored);
        }

        foreach (var material in await db.Materials
                     .Where(m => snapshot.EarlierMerges.Contains(m.Id) && m.MergedIntoId == to.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
            material.RedirectMergedTo(from.Id);

        from.UndoMerge(MaterialEnumExtensions.ParseMaterialStatus(snapshot.FromStatus));
        from.UpdatedAt = now.UtcDateTime;
        from.UpdatedBy = actorId;

        var context = new MaterialMergeContext(
            log.Id, from.Id, to.Id, db.Database.GetDbConnection(), tx.GetDbTransaction());
        foreach (var participant in _participants)
            await participant.UndoAsync(context, ct).ConfigureAwait(false);

        await PublishUpdatedAsync(from, ["status", "mergedIntoId"], actorId, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);

        db.ChangeTracker.Clear();
        return await LoadDetailAsync(log.FromId, ct).ConfigureAwait(false);
    }

    private static Result<MaterialDetail> UndoUnavailable() => Fail<MaterialDetail>(
        CoreErrorCodes.MaterialMergeUndoUnavailable, "This merge cannot be undone; undo any later merge first.");

    private sealed record MergeSnapshot(
        string FromStatus, Guid[] MovedAliases, Guid[] AddedAliases, Guid[] CreatedPairs,
        PairBefore[] RemovedPairs, Guid[] EarlierMerges);

    private sealed record PairBefore(Guid First, Guid Second, string? Note);

    private static Result<MaterialDetail> MergeInvalid(string message) =>
        Fail<MaterialDetail>(CoreErrorCodes.MaterialMergeInvalid, message);

    // ----------------------------------------------------------- substitutes
    public async Task<Result<AlternativeSummary>> AddAlternativeAsync(
        Guid materialId, Guid actorId, AddAlternativeRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<AlternativeSummary>();

        var otherId = request.AlternativeMaterialId;
        if (otherId == materialId)
            return Fail<AlternativeSummary>(CoreErrorCodes.MaterialAlternativeInvalid,
                "A material cannot be its own alternative.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var statuses = await db.Materials.AsNoTracking()
            .Where(m => m.Id == materialId || m.Id == otherId)
            .Select(m => m.Status).ToListAsync(ct).ConfigureAwait(false);
        if (statuses.Count != 2) return MaterialNotFound<AlternativeSummary>();
        if (statuses.Contains(MaterialStatus.Merged))
            return Fail<AlternativeSummary>(CoreErrorCodes.MaterialAlternativeInvalid,
                "A merged material cannot take alternatives.");

        var (first, second) = MaterialAlternative.Order(materialId, otherId);
        var pair = await db.MaterialAlternatives.AsNoTracking()
            .SingleOrDefaultAsync(a => a.MaterialId == first && a.AlternativeMaterialId == second, ct)
            .ConfigureAwait(false);

        if (pair is null)
        {
            pair = MaterialAlternative.Create(Guid.CreateVersion7(), tenant.Current, materialId, otherId, request.Note);
            pair.CreatedBy = actorId;
            pair.UpdatedBy = actorId;
            db.MaterialAlternatives.Add(pair);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(new AlternativeSummary(pair.Id, otherId, pair.Note));
    }

    public async Task<Result<bool>> DeleteAlternativeAsync(
        Guid materialId, Guid alternativeId, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<bool>();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var pair = await db.MaterialAlternatives.SingleOrDefaultAsync(
            a => a.Id == alternativeId && (a.MaterialId == materialId || a.AlternativeMaterialId == materialId), ct)
            .ConfigureAwait(false);
        if (pair is null)
            return Result.Failure<bool>(Error.NotFound(
                CoreErrorCodes.MaterialAlternativeNotFound, "Alternative not found."));

        db.MaterialAlternatives.Remove(pair);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return Result.Success(true);
    }

    // ----------------------------------------------------------------- match
    // score = 0.50 trigram + 0.30 alias equals + 0.10 category hint + 0.10 share of matching-key specs found
    public async Task<Result<MaterialMatchResult>> MatchAsync(
        MatchMaterialRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialMatchResult>();

        var text = MaterialNormalization.Normalize(request.Text);
        if (text.Length == 0)
            return Fail<MaterialMatchResult>(CoreErrorCodes.MaterialMatchTextRequired, "Text to match is required.");

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var similar = await db.Database.SqlQuery<SimilarRow>($"""
                SELECT id, similarity(search_text, {text})::double precision AS score
                FROM core.materials
                WHERE status IN ('active', 'merged') AND similarity(search_text, {text}) > 0.05
                ORDER BY 2 DESC
                LIMIT 50
                """).ToListAsync(ct).ConfigureAwait(false);

        // A supplier's own wording beats the global one (BR-COR-37).
        var supplierId = request.SupplierId == Guid.Empty ? null : request.SupplierId;
        var aliasHits = await db.MaterialAliases.AsNoTracking()
            .Where(a => a.NormalizedAlias == text && (a.SupplierPartyId == null || a.SupplierPartyId == supplierId))
            .ToListAsync(ct).ConfigureAwait(false);
        var alias = aliasHits.FirstOrDefault(a => a.SupplierPartyId != null) ?? aliasHits.FirstOrDefault();

        var ids = similar.Select(s => s.Id).ToHashSet();
        if (alias is not null) ids.Add(alias.MaterialId);

        // Merged records stand for their target; inactive and pending ones are never offered.
        var found = await db.Materials.AsNoTracking()
            .Where(m => ids.Contains(m.Id)).ToListAsync(ct).ConfigureAwait(false);
        var trigram = new Dictionary<Guid, double>();
        foreach (var material in found)
        {
            var target = material.MergedIntoId ?? material.Id;
            var score = similar.FirstOrDefault(s => s.Id == material.Id)?.Score ?? 0d;
            trigram[target] = Math.Max(score, trigram.GetValueOrDefault(target));
        }

        var aliasTargetId = alias is null
            ? (Guid?)null
            : (found.FirstOrDefault(m => m.Id == alias.MaterialId)?.MergedIntoId ?? alias.MaterialId);

        var targetIds = trigram.Keys.ToList();
        var targets = await db.Materials.AsNoTracking()
            .Where(m => targetIds.Contains(m.Id) && m.Status == MaterialStatus.Active)
            .ToListAsync(ct).ConfigureAwait(false);
        var categoryIds = targets.Select(m => m.CategoryId).Distinct().ToList();
        var categories = await db.MaterialCategories.AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct).ConfigureAwait(false);
        var keys = await db.MaterialCategoryAttributes.AsNoTracking()
            .Where(a => categoryIds.Contains(a.CategoryId) && a.IsMatchingKey)
            .ToListAsync(ct).ConfigureAwait(false);

        var hint = MaterialNormalization.Normalize(request.CategoryHint);
        var padded = " " + text + " ";
        var candidates = new List<Construction.Core.Contracts.Dtos.MaterialMatchCandidate>();
        foreach (var material in targets)
        {
            var reasons = new List<string>();
            var score = 0.50m * (decimal)trigram[material.Id];
            if (trigram[material.Id] > 0) reasons.Add("trigram");

            if (aliasTargetId == material.Id)
            {
                score += 0.30m;
                reasons.Add(alias!.SupplierPartyId is null ? "alias_global" : "alias_supplier");
            }

            var category = categories[material.CategoryId];
            if (hint.Length > 0
                && new[] { category.Code, category.NameEn, category.NameAr }
                    .Any(v => MaterialNormalization.Normalize(v) == hint))
            {
                score += 0.10m;
                reasons.Add("category_hint");
            }

            var values = new List<string>();
            foreach (var key in keys.Where(k => k.CategoryId == material.CategoryId))
            {
                if (material.Specs.RootElement.TryGetProperty(key.AttrKey, out var value)
                    && value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                {
                    values.Add(MaterialNormalization.Normalize(value.ValueKind == JsonValueKind.String
                        ? value.GetString()
                        : value.GetDecimal().ToString(CultureInfo.InvariantCulture)));
                }
            }

            var agreeing = values.Count(v => v.Length > 0 && padded.Contains(" " + v + " ", StringComparison.Ordinal));
            if (agreeing > 0)
            {
                score += 0.10m * agreeing / values.Count;
                reasons.Add("attributes");
            }

            if (score > 0)
                candidates.Add(new Construction.Core.Contracts.Dtos.MaterialMatchCandidate(material.Id, Math.Round(score, 2), reasons));
        }

        var top = candidates.OrderByDescending(c => c.Score).ThenBy(c => c.MaterialId).Take(5).ToList();
        var autoMatch = top.Count > 0 && top[0].Score >= 0.85m
                        && top[0].Score - (top.Count > 1 ? top[1].Score : 0m) >= 0.15m;

        return Result.Success(new MaterialMatchResult(autoMatch, MatchVersion, top));
    }

    private async Task<List<MaterialWarning>> FindSimilarAsync(Guid id, string searchText, CancellationToken ct)
    {
        var similar = await db.Database.SqlQuery<SimilarRow>($"""
                SELECT id, similarity(search_text, {searchText})::double precision AS score
                FROM core.materials
                WHERE id <> {id} AND status IN ('active', 'pending_review')
                  AND similarity(search_text, {searchText}) >= {DuplicateThreshold}
                ORDER BY 2 DESC
                LIMIT 3
                """).ToListAsync(ct).ConfigureAwait(false);
        if (similar.Count == 0) return [];

        var ids = similar.Select(s => s.Id).ToList();
        return await db.Materials.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(m => new MaterialWarning(CoreErrorCodes.MaterialDuplicateWarning, m.Id, m.Code))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    private sealed record SimilarRow(Guid Id, double Score);
}
