using System.Data.Common;
using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Contracts.Events;
using Construction.Planning.Core.Application.Progress;
using Construction.Planning.Core.Application.Settings;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;

namespace Construction.Planning.Infrastructure.Progress;

public sealed class ProgressEntryService(PlanningDbContext db, ITenantContext tenant, IProjectContext projects,
    IPlanningNumberGateway numbers, IWorkPackageDirectory workPackages, IApprovedBudgetWeights budgets,
    IClock clock, IConfiguration configuration, IPlanningSettingsService settings, IFileEvidenceGateway files)
    : IProgressEntryService, IVerifiedProgressQuery
{
    async Task<VerifiedProgressDto?> IVerifiedProgressQuery.GetAsync(Guid projectId, CancellationToken ct)
    {
        var verified = await db.ProgressEntries.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == "verified")
            .ToListAsync(ct).ConfigureAwait(false);
        if (verified.Count == 0) return null;
        var rollup = (await new ProgressRollupLoader(db, workPackages, budgets)
            .RollupAsync(projectId, verified, verifiedOnly: true, ct).ConfigureAwait(false)).Result;
        return new VerifiedProgressDto(rollup.ProjectPercentage, rollup.WorkPackagePercentages);
    }

    public async Task<Result<ProgressEntryDto>> CreateAsync(Guid actor, CreateProgressEntryInput input, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var result = await CreateCoreAsync(actor, input, ct).ConfigureAwait(false);
        if (result.IsFailure)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ProgressEntryDto>(result.Error);
        }
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(result.Value));
    }

    /// <summary>
    /// Adds a progress entry inside the caller's open transaction. The caller must save and
    /// commit (or roll back) so the entry stays atomic with its source operation.
    /// </summary>
    public async Task<Result<ProgressEntryDto>> CreateInTransactionAsync(Guid actor, CreateProgressEntryInput input,
        CancellationToken ct = default)
    {
        var result = await CreateCoreAsync(actor, input, ct).ConfigureAwait(false);
        return result.IsFailure
            ? Result.Failure<ProgressEntryDto>(result.Error)
            : Result.Success(ToDto(result.Value));
    }

    private async Task<Result<ProgressEntry>> CreateCoreAsync(Guid actor, CreateProgressEntryInput input,
        CancellationToken ct)
    {
        var activity = await db.Activities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.ActivityId && !x.IsDeleted, ct).ConfigureAwait(false);
        if (activity?.WorkPackageId is not Guid wpId) return Result.Failure<ProgressEntry>(NotFound());
        var access = await projects.EnsureAccessAsync(activity.ProjectId, true, PlanningPermissions.ProgressCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<ProgressEntry>(access.Error);
        var wp = await workPackages.FindAsync(activity.ProjectId, wpId, ct).ConfigureAwait(false);
        if (wp is null || wp.Status is not ("planned" or "active")) return Result.Failure<ProgressEntry>(Invalid("planning.activity_reference_invalid"));
        if (wp.ProgressMethod is not ("quantity" or "milestone" or "stage"))
            return Result.Failure<ProgressEntry>(Invalid("planning.progress_method_not_available"));
        var today = Today();
        if (input.EntryDate < today.AddDays(-7)) return Result.Failure<ProgressEntry>(Invalid("planning.progress_entry_invalid"));
        try
        {
            var tx = db.Database.CurrentTransaction
                ?? throw new InvalidOperationException("A transaction is required to create progress.");
            if (await LockWorkPackageAsync(wpId, ct).ConfigureAwait(false) != wpId ||
                await LockActivityAsync(activity.Id, ct).ConfigureAwait(false) != activity.Id)
                return Result.Failure<ProgressEntry>(NotFound());
            activity = await db.Activities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.ActivityId && !x.IsDeleted, ct).ConfigureAwait(false);
            if (activity?.WorkPackageId != wpId || activity.ProjectId != wp.ProjectId)
                return Result.Failure<ProgressEntry>(NotFound());
            var schedule = await db.Schedules.AsNoTracking().SingleAsync(x => x.Id == activity.ScheduleId, ct).ConfigureAwait(false);
            if (schedule.Status != ScheduleStatus.Active) return Result.Failure<ProgressEntry>(Invalid("planning.schedule_frozen"));
            var effective = await settings.GetEffectiveAsync(activity.ProjectId, ct).ConfigureAwait(false);
            var id = Guid.CreateVersion7();
            var number = await numbers.AllocateAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), "PLN_PE", id, ct).ConfigureAwait(false);
            ProgressEntry entry;
            if (wp.ProgressMethod == "quantity")
            {
                if (activity.Type != ActivityType.Task || activity.PlannedQuantity is null || activity.UnitCode is null || input.QuantityDone is null)
                    return Result.Failure<ProgressEntry>(Invalid("planning.progress_entry_invalid"));
                var previous = await PreviousQuantityAsync(activity.Id, excludeId: null, ct).ConfigureAwait(false);
                entry = ProgressEntry.CreateQuantity(id, tenant.Current, activity.ProjectId, wpId, activity.Id, activity.ZoneId,
                    input.EntryDate, today, actor, input.QuantityDone.Value, input.UnitCode ?? string.Empty,
                    activity.UnitCode, activity.PlannedQuantity.Value, previous, number,
                    effective.ProgressAllowOver100, photoFileIds: input.PhotoFileIds);
            }
            else if (wp.ProgressMethod == "milestone")
            {
                if (activity.Type != ActivityType.Milestone || input.MilestoneDone is null)
                    return Result.Failure<ProgressEntry>(Invalid("planning.progress_entry_invalid"));
                entry = ProgressEntry.CreateMilestone(id, tenant.Current, activity.ProjectId, wpId, activity.Id, activity.ZoneId,
                    input.EntryDate, today, actor, input.MilestoneDone.Value, number,
                    photoFileIds: input.PhotoFileIds);
            }
            else
            {
                if (activity.Type != ActivityType.Task || input.Stages is null)
                    return Result.Failure<ProgressEntry>(Invalid("planning.progress_entry_invalid"));
                var configured = await db.WorkPackageStages.AsNoTracking().Where(x => x.WorkPackageId == wpId)
                    .OrderBy(x => x.StageNo).ToListAsync(ct).ConfigureAwait(false);
                if (configured.Count == 0 || input.Stages.Count != configured.Count ||
                    input.Stages.Select(x => x.StageId).Distinct().Count() != input.Stages.Count ||
                    !input.Stages.Select(x => x.StageId).ToHashSet().SetEquals(configured.Select(x => x.Id)))
                    return Result.Failure<ProgressEntry>(Invalid("planning.stage_weights_invalid"));
                var stageValues = input.Stages.ToDictionary(x => x.StageId, x => x.PctDone);
                entry = ProgressEntry.CreateStage(id, tenant.Current, activity.ProjectId, wpId, activity.Id, activity.ZoneId,
                    input.EntryDate, today, actor, configured.Select(x => new StageProgress(x.Id, x.WeightPct, stageValues[x.Id])).ToArray(), number,
                    photoFileIds: input.PhotoFileIds);
            }
            var photos = input.PhotoFileIds ?? [];
            await ValidatePhotosAsync(photos, tx.GetDbTransaction(), ct).ConfigureAwait(false);
            var previousPct = await PreviousReportedPctAsync(activity.Id, excludeId: null, ct).ConfigureAwait(false);
            var delta = entry.ReportedPct - previousPct;
            if (delta < 0m)
            {
                if (string.IsNullOrWhiteSpace(input.Reason))
                    return Result.Failure<ProgressEntry>(Invalid("planning.backward_reason_required"));
                entry.AnnotateBackwardReason(input.Reason);
            }
            if (effective.PhotoRequiredForProgress && delta >= effective.PhotoRequiredMinDeltaPct && photos.Count == 0)
                return Result.Failure<ProgressEntry>(Invalid("planning.progress_photo_required"));
            db.ProgressEntries.Add(entry);
            var outbox = new EfOutboxWriter(db, tenant, clock);
            outbox.Publish(BuildRecordedEvent(entry), entry.ProjectId, actor);
            if (!effective.VerificationRequired)
                await AutoVerifyAsync(activity.PlannedQuantity, entry, actor, outbox, ct).ConfigureAwait(false);
            return Result.Success(entry);
        }
        catch (DomainRuleViolation ex) { return Result.Failure<ProgressEntry>(Invalid(ex.Code)); }
    }

    public async Task<Result<ProgressEntryDto>> CorrectAsync(Guid actor, Guid id, uint? version,
        CorrectProgressEntryInput input, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(input.Reason))
            return Result.Failure<ProgressEntryDto>(Invalid("planning.reason_required"));
        var old = await db.ProgressEntries.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (old is null) return Result.Failure<ProgressEntryDto>(NotFound());
        var access = await projects.EnsureAccessAsync(old.ProjectId, true, PlanningPermissions.ProgressCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<ProgressEntryDto>(access.Error);
        if (version is not null && version != old.RowVersion)
            return Result.Failure<ProgressEntryDto>(Precondition());
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            if (await LockProjectAsync(old.ProjectId, ct).ConfigureAwait(false) != old.ProjectId ||
                await LockWorkPackageAsync(old.WorkPackageId, ct).ConfigureAwait(false) != old.WorkPackageId ||
                await LockActivityAsync(old.ActivityId, ct).ConfigureAwait(false) != old.ActivityId)
                return Result.Failure<ProgressEntryDto>(NotFound());
            await db.Entry(old).ReloadAsync(ct).ConfigureAwait(false);
            if (version is not null && version != old.RowVersion) return Result.Failure<ProgressEntryDto>(Precondition());
            if (old.Status == "superseded") return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_superseded"));
            var activity = await db.Activities.AsNoTracking().SingleAsync(x => x.Id == old.ActivityId, ct).ConfigureAwait(false);
            var wp = await workPackages.FindAsync(old.ProjectId, old.WorkPackageId, ct).ConfigureAwait(false);
            if (wp is null || wp.ProgressMethod is not ("quantity" or "milestone" or "stage"))
                return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_method_not_available"));
            var schedule = await db.Schedules.AsNoTracking().SingleAsync(x => x.Id == activity.ScheduleId, ct).ConfigureAwait(false);
            if (schedule.Status != ScheduleStatus.Active)
                return Result.Failure<ProgressEntryDto>(Invalid("planning.schedule_frozen"));
            var today = Today();
            var entryDate = input.EntryDate ?? old.EntryDate;
            if (entryDate < today.AddDays(-7) || entryDate > today)
                return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
            var effective = await settings.GetEffectiveAsync(old.ProjectId, ct).ConfigureAwait(false);
            var replacementId = Guid.CreateVersion7();
            var number = await numbers.AllocateAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), "PLN_PE",
                replacementId, ct).ConfigureAwait(false);
            ProgressEntry replacement;
            if (wp.ProgressMethod == "quantity")
            {
                if (activity.Type != ActivityType.Task || activity.PlannedQuantity is null || activity.UnitCode is null ||
                    input.QuantityDone is null)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                var previous = await PreviousQuantityAsync(activity.Id, excludeId: old.Id, ct).ConfigureAwait(false);
                replacement = ProgressEntry.CreateQuantity(replacementId, tenant.Current, old.ProjectId, old.WorkPackageId,
                    old.ActivityId, old.ZoneId, entryDate, today, actor, input.QuantityDone.Value,
                    input.UnitCode ?? old.UnitCode ?? string.Empty, activity.UnitCode, activity.PlannedQuantity.Value,
                    previous, number, effective.ProgressAllowOver100, supersedesProgressRecordId: old.Id,
                    reason: input.Reason, photoFileIds: old.PhotoFileIds);
            }
            else if (wp.ProgressMethod == "milestone")
            {
                if (activity.Type != ActivityType.Milestone || input.MilestoneDone is null)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                replacement = ProgressEntry.CreateMilestone(replacementId, tenant.Current, old.ProjectId,
                    old.WorkPackageId, old.ActivityId, old.ZoneId, entryDate, today, actor, input.MilestoneDone.Value,
                    number, supersedesProgressRecordId: old.Id, reason: input.Reason, photoFileIds: old.PhotoFileIds);
            }
            else
            {
                if (activity.Type != ActivityType.Task || input.Stages is null)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                var configured = await db.WorkPackageStages.AsNoTracking().Where(x => x.WorkPackageId == old.WorkPackageId)
                    .OrderBy(x => x.StageNo).ToListAsync(ct).ConfigureAwait(false);
                if (configured.Count == 0 || input.Stages.Count != configured.Count ||
                    input.Stages.Select(x => x.StageId).Distinct().Count() != input.Stages.Count ||
                    !input.Stages.Select(x => x.StageId).ToHashSet().SetEquals(configured.Select(x => x.Id)))
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.stage_weights_invalid"));
                var stageValues = input.Stages.ToDictionary(x => x.StageId, x => x.PctDone);
                replacement = ProgressEntry.CreateStage(replacementId, tenant.Current, old.ProjectId,
                    old.WorkPackageId, old.ActivityId, old.ZoneId, entryDate, today, actor,
                    configured.Select(x => new StageProgress(x.Id, x.WeightPct, stageValues[x.Id])).ToArray(),
                    number, supersedesProgressRecordId: old.Id, reason: input.Reason, photoFileIds: old.PhotoFileIds);
            }
            old.Supersede(replacementId);
            db.ProgressEntries.Add(replacement);
            new EfOutboxWriter(db, tenant, clock).Publish(BuildRecordedEvent(replacement), replacement.ProjectId, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(replacement));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            db.ChangeTracker.Clear();
            return Result.Failure<ProgressEntryDto>(Invalid(ex.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            db.ChangeTracker.Clear();
            return Result.Failure<ProgressEntryDto>(Precondition());
        }
    }

    public async Task<Result<IReadOnlyList<ProgressEntryDto>>> BulkVerifyAsync(Guid actor, IReadOnlyList<Guid> ids,
        CancellationToken ct = default)
    {
        if (ids is null || ids.Count == 0 || ids.Count > 100 || ids.Any(x => x == Guid.Empty))
            return Result.Failure<IReadOnlyList<ProgressEntryDto>>(Invalid("planning.progress_entry_invalid"));
        var results = new List<ProgressEntryDto>();
        foreach (var id in ids.Distinct())
        {
            var result = await VerifyAsync(actor, id, null, new VerifyProgressEntryInput(null), ct).ConfigureAwait(false);
            if (result.IsFailure) return Result.Failure<IReadOnlyList<ProgressEntryDto>>(result.Error);
            results.Add(result.Value);
        }
        return Result.Success<IReadOnlyList<ProgressEntryDto>>(results);
    }

    public async Task<Result<ProgressEntryDto>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await db.ProgressEntries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (entry is null) return Result.Failure<ProgressEntryDto>(NotFound());
        var access = await projects.EnsureAccessAsync(entry.ProjectId, false, PlanningPermissions.ProgressView, ct).ConfigureAwait(false);
        return access.IsFailure ? Result.Failure<ProgressEntryDto>(access.Error) : Result.Success(ToDto(entry));
    }

    public async Task<Result<IReadOnlyList<ProgressEntryDto>>> ListAsync(Guid projectId, bool queue, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, false,
            queue ? PlanningPermissions.ProgressVerify : PlanningPermissions.ProgressView, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<IReadOnlyList<ProgressEntryDto>>(access.Error);
        var query = db.ProgressEntries.AsNoTracking().Where(x => x.ProjectId == projectId);
        if (queue) query = query.Where(x => x.Status == "entered");
        var entries = await query.OrderByDescending(x => x.EntryDate).ThenByDescending(x => x.Id).Take(100).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<ProgressEntryDto>>(entries.Select(ToDto).ToArray());
    }

    public async Task<Result<ProgressEntryDto>> VerifyAsync(Guid actor, Guid id, uint? version,
        VerifyProgressEntryInput input, CancellationToken ct = default)
    {
        var entry = await db.ProgressEntries.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (entry is null) return Result.Failure<ProgressEntryDto>(NotFound());
        var access = await projects.EnsureAccessAsync(entry.ProjectId, true, PlanningPermissions.ProgressVerify, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<ProgressEntryDto>(access.Error);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            if (await LockProjectAsync(entry.ProjectId, ct).ConfigureAwait(false) != entry.ProjectId ||
                await LockWorkPackageAsync(entry.WorkPackageId, ct).ConfigureAwait(false) != entry.WorkPackageId ||
                await LockActivityAsync(entry.ActivityId, ct).ConfigureAwait(false) != entry.ActivityId)
                return Result.Failure<ProgressEntryDto>(NotFound());
            await db.Entry(entry).ReloadAsync(ct).ConfigureAwait(false);
            if (version is not null && version != entry.RowVersion) return Result.Failure<ProgressEntryDto>(Precondition());
            var activity = await db.Activities.AsNoTracking().SingleAsync(x => x.Id == entry.ActivityId, ct).ConfigureAwait(false);
            var effective = await settings.GetEffectiveAsync(entry.ProjectId, ct).ConfigureAwait(false);
            decimal? verifiedQuantity = null;
            decimal? cumulative = null;
            decimal percentage;
            if (entry.Method == "quantity")
            {
                if (activity.PlannedQuantity is not > 0) return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                verifiedQuantity = input.VerifiedQty ?? entry.QuantityDone;
                cumulative = await db.ProgressEntries.Where(x => x.ActivityId == entry.ActivityId && x.Status == "verified")
                    .SumAsync(x => x.VerifiedQty ?? 0m, ct).ConfigureAwait(false) + verifiedQuantity;
                if (cumulative > activity.PlannedQuantity && !effective.ProgressAllowOver100)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_over_100"));
                percentage = decimal.Round(Math.Min(100m, cumulative!.Value / activity.PlannedQuantity.Value * 100m),
                    4, MidpointRounding.AwayFromZero);
            }
            else if (entry.Method is "milestone" or "stage") percentage = entry.ReportedPct;
            else return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_method_not_available"));
            entry.Verify(actor, verifiedQuantity, percentage);
            var rollup = await CalculateRollupAsync(entry, ct).ConfigureAwait(false);
            var evt = new ProgressVerifiedV1(entry.Id, entry.Version, entry.WorkPackageId, entry.ActivityId,
                entry.ZoneId, entry.EntryDate, verifiedQuantity, cumulative, entry.UnitCode, rollup.ActivityPct,
                rollup.Rollup.WorkPackagePercentages[entry.WorkPackageId], rollup.Rollup.ProjectPercentage, rollup.Rollup.WeightBasis,
                Today(), actor, false, false, entry.SupersedesProgressRecordId);
            new EfOutboxWriter(db, tenant, clock).Publish(evt, entry.ProjectId, actor);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(entry));
        }
        catch (DomainRuleViolation ex) { await tx.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<ProgressEntryDto>(Invalid(ex.Code)); }
        catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<ProgressEntryDto>(Precondition()); }
    }

    public async Task<Result<ProgressEntryDto>> RejectAsync(Guid actor, Guid id, uint? version, string reason, CancellationToken ct = default)
    {
        var entry = await db.ProgressEntries.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (entry is null) return Result.Failure<ProgressEntryDto>(NotFound());
        var access = await projects.EnsureAccessAsync(entry.ProjectId, true, PlanningPermissions.ProgressVerify, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<ProgressEntryDto>(access.Error);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            if (await LockProjectAsync(entry.ProjectId, ct).ConfigureAwait(false) != entry.ProjectId ||
                await LockWorkPackageAsync(entry.WorkPackageId, ct).ConfigureAwait(false) != entry.WorkPackageId ||
                await LockActivityAsync(entry.ActivityId, ct).ConfigureAwait(false) != entry.ActivityId)
                return Result.Failure<ProgressEntryDto>(NotFound());
            await db.Entry(entry).ReloadAsync(ct).ConfigureAwait(false);
            if (version is not null && version != entry.RowVersion) return Result.Failure<ProgressEntryDto>(Precondition());
            entry.Reject(actor, reason);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(entry));
        }
        catch (DomainRuleViolation ex) { return Result.Failure<ProgressEntryDto>(Invalid(ex.Code)); }
        catch (DbUpdateConcurrencyException) { return Result.Failure<ProgressEntryDto>(Precondition()); }
    }

    private async Task AutoVerifyAsync(decimal? plannedQuantity, ProgressEntry entry, Guid actor,
        EfOutboxWriter outbox, CancellationToken ct)
    {
        decimal? verifiedQty = null;
        decimal? cumulative = null;
        decimal percentage;
        if (entry.Method == "quantity")
        {
            verifiedQty = entry.QuantityDone;
            var previousVerified = await db.ProgressEntries
                .Where(x => x.ActivityId == entry.ActivityId && x.Status == "verified")
                .SumAsync(x => x.VerifiedQty ?? 0m, ct).ConfigureAwait(false);
            var cumulativeValue = previousVerified + verifiedQty!.Value;
            cumulative = cumulativeValue;
            percentage = decimal.Round(Math.Min(100m, cumulativeValue / plannedQuantity!.Value * 100m),
                4, MidpointRounding.AwayFromZero);
        }
        else percentage = entry.ReportedPct;
        entry.AutoVerify(verifiedQty, percentage);
        var rollup = await CalculateRollupAsync(entry, ct).ConfigureAwait(false);
        var evt = new ProgressVerifiedV1(entry.Id, entry.Version, entry.WorkPackageId, entry.ActivityId,
            entry.ZoneId, entry.EntryDate, verifiedQty, cumulative, entry.UnitCode, rollup.ActivityPct,
            rollup.Rollup.WorkPackagePercentages[entry.WorkPackageId], rollup.Rollup.ProjectPercentage,
            rollup.Rollup.WeightBasis, Today(), actor, false, true, entry.SupersedesProgressRecordId);
        outbox.Publish(evt, entry.ProjectId, actor);
    }

    private async Task ValidatePhotosAsync(IReadOnlyList<Guid> photoIds, DbTransaction transaction, CancellationToken ct)
    {
        if (photoIds.Count == 0) return;
        var connection = db.Database.GetDbConnection();
        foreach (var fileId in photoIds)
        {
            var state = await files.GetStateAsync(connection, transaction, fileId, ct).ConfigureAwait(false);
            if (state is null || !state.IsUsableAsEvidence)
                throw new DomainRuleViolation("planning.progress_photo_invalid");
        }
    }

    private async Task<decimal> PreviousReportedPctAsync(Guid activityId, Guid? excludeId, CancellationToken ct)
    {
        var query = db.ProgressEntries.AsNoTracking()
            .Where(x => x.ActivityId == activityId && x.Status != "rejected" && x.Status != "superseded" &&
                        (excludeId == null || x.Id != excludeId));
        return await query.OrderByDescending(x => x.EntryDate).ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id).Select(x => x.ReportedPct).FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    private Task<decimal> PreviousQuantityAsync(Guid activityId, Guid? excludeId, CancellationToken ct) =>
        db.ProgressEntries
            .Where(x => x.ActivityId == activityId && x.Method == "quantity" &&
                        x.Status != "rejected" && x.Status != "superseded" &&
                        (excludeId == null || x.Id != excludeId))
            .SumAsync(x => x.QuantityDone ?? 0m, ct);

    private async Task<CalculatedProgressRollup> CalculateRollupAsync(ProgressEntry current, CancellationToken ct)
    {
        var verified = await db.ProgressEntries.AsNoTracking().Where(x => x.ProjectId == current.ProjectId && x.Status == "verified")
            .ToListAsync(ct).ConfigureAwait(false);
        verified.RemoveAll(x => x.Id == current.Id);
        verified.Add(current);
        var (rows, rollup) = await new ProgressRollupLoader(db, workPackages, budgets)
            .RollupAsync(current.ProjectId, verified, verifiedOnly: true, ct).ConfigureAwait(false);
        return new CalculatedProgressRollup(rollup, rows.Single(x => x.ActivityId == current.ActivityId).VerifiedPct);
    }

    private static ProgressRecordedV1 BuildRecordedEvent(ProgressEntry entry) =>
        new(entry.Id, entry.Version, entry.WorkPackageId, entry.ActivityId, entry.ZoneId, entry.EntryDate,
            entry.Method, entry.QuantityDone, entry.CumulativeQuantity, entry.UnitCode, entry.ReportedPct,
            entry.EnteredBy, entry.SupersedesProgressRecordId, entry.SupersedesProgressRecordId is null ? null : entry.Reason);

    private Task<Guid> LockActivityAsync(Guid activityId, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM planning.activities WHERE id = {activityId} AND NOT is_deleted FOR UPDATE")
            .SingleOrDefaultAsync(ct);
    private Task<Guid> LockWorkPackageAsync(Guid workPackageId, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM core.work_packages WHERE id = {workPackageId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
    private Task<Guid> LockProjectAsync(Guid projectId, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM core.projects WHERE id = {projectId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById(configuration["Planning:TimeZone"] ?? "Africa/Cairo")).DateTime);
    private static Error Invalid(string code) => Error.Validation(code, PlanningErrorCodes.English(code));
    private static Error NotFound() => Error.NotFound("planning.progress_entry_not_found", "The progress entry was not found.");
    private static Error Precondition() => Error.PreconditionFailed("concurrency.precondition_failed", "The progress entry has changed.");
    private static ProgressEntryDto ToDto(ProgressEntry x) => new(x.Id, x.EntryNo, x.ProjectId, x.WorkPackageId,
        x.ActivityId, x.ZoneId, x.EntryDate, x.Method, x.QuantityDone, x.CumulativeQuantity, x.UnitCode,
        x.ReportedPct, x.VerifiedQty, x.VerifiedPct, x.Status, x.EnteredBy, x.VerifiedBy, x.Reason, x.Version, x.RowVersion,
        x.Method == "stage" ? x.StageLines.Select(line => new StageProgressDto(line.StageId, line.WeightPct, line.PctDone)).ToArray() : null,
        x.SupersedesProgressRecordId, x.AutoVerified, x.PhotoFileIds);

    private sealed record CalculatedProgressRollup(ProgressRollupResult Rollup, decimal ActivityPct);
}
