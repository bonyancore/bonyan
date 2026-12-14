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
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;

namespace Construction.Planning.Infrastructure.Progress;

public sealed class ProgressEntryService(PlanningDbContext db, ITenantContext tenant, IProjectContext projects,
    IPlanningNumberGateway numbers, IWorkPackageDirectory workPackages, IApprovedBudgetWeights budgets,
    IClock clock, IConfiguration configuration) : IProgressEntryService, IVerifiedProgressQuery
{
    async Task<VerifiedProgressDto?> IVerifiedProgressQuery.GetAsync(Guid projectId, CancellationToken ct)
    {
        var verified = await db.ProgressEntries.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == "verified")
            .ToListAsync(ct).ConfigureAwait(false);
        if (verified.Count == 0) return null;
        var rollup = (await RollupAsync(projectId, verified, ct).ConfigureAwait(false)).Result;
        return new VerifiedProgressDto(rollup.ProjectPercentage, rollup.WorkPackagePercentages);
    }

    public async Task<Result<ProgressEntryDto>> CreateAsync(Guid actor, CreateProgressEntryInput input, CancellationToken ct = default)
    {
        var activity = await db.Activities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.ActivityId && !x.IsDeleted, ct).ConfigureAwait(false);
        if (activity?.WorkPackageId is not Guid wpId) return Result.Failure<ProgressEntryDto>(NotFound());
        var access = await projects.EnsureAccessAsync(activity.ProjectId, true, PlanningPermissions.ProgressCreate, ct).ConfigureAwait(false);
        if (access.IsFailure) return Result.Failure<ProgressEntryDto>(access.Error);
        var wp = await workPackages.FindAsync(activity.ProjectId, wpId, ct).ConfigureAwait(false);
        if (wp is null || wp.Status is not ("planned" or "active")) return Result.Failure<ProgressEntryDto>(Invalid("planning.activity_reference_invalid"));
        if (wp.ProgressMethod is not ("quantity" or "milestone" or "stage"))
            return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_method_not_available"));
        var today = Today();
        if (input.EntryDate < today.AddDays(-7)) return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            if (await LockWorkPackageAsync(wpId, ct).ConfigureAwait(false) != wpId ||
                await LockActivityAsync(activity.Id, ct).ConfigureAwait(false) != activity.Id)
                return Result.Failure<ProgressEntryDto>(NotFound());
            activity = await db.Activities.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.ActivityId && !x.IsDeleted, ct).ConfigureAwait(false);
            if (activity?.WorkPackageId != wpId || activity.ProjectId != wp.ProjectId)
                return Result.Failure<ProgressEntryDto>(NotFound());
            var schedule = await db.Schedules.AsNoTracking().SingleAsync(x => x.Id == activity.ScheduleId, ct).ConfigureAwait(false);
            if (schedule.Status != ScheduleStatus.Active) return Result.Failure<ProgressEntryDto>(Invalid("planning.schedule_frozen"));
            var id = Guid.CreateVersion7();
            var number = await numbers.AllocateAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), "PLN_PE", id, ct).ConfigureAwait(false);
            ProgressEntry entry;
            if (wp.ProgressMethod == "quantity")
            {
                if (activity.Type != ActivityType.Task || activity.PlannedQuantity is null || activity.UnitCode is null || input.QuantityDone is null)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                var previous = await db.ProgressEntries.Where(x => x.ActivityId == activity.Id && x.Method == "quantity" && x.Status != "rejected")
                    .SumAsync(x => x.QuantityDone ?? 0m, ct).ConfigureAwait(false);
                entry = ProgressEntry.CreateQuantity(id, tenant.Current, activity.ProjectId, wpId, activity.Id, activity.ZoneId,
                    input.EntryDate, today, actor, input.QuantityDone.Value, input.UnitCode ?? string.Empty,
                    activity.UnitCode, activity.PlannedQuantity.Value, previous, number);
            }
            else if (wp.ProgressMethod == "milestone")
            {
                if (activity.Type != ActivityType.Milestone || input.MilestoneDone is null)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                entry = ProgressEntry.CreateMilestone(id, tenant.Current, activity.ProjectId, wpId, activity.Id, activity.ZoneId,
                    input.EntryDate, today, actor, input.MilestoneDone.Value, number);
            }
            else
            {
                if (activity.Type != ActivityType.Task || input.Stages is null)
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                var configured = await db.WorkPackageStages.AsNoTracking().Where(x => x.WorkPackageId == wpId)
                    .OrderBy(x => x.StageNo).ToListAsync(ct).ConfigureAwait(false);
                if (configured.Count == 0 || input.Stages.Count != configured.Count ||
                    input.Stages.Select(x => x.StageId).Distinct().Count() != input.Stages.Count ||
                    !input.Stages.Select(x => x.StageId).ToHashSet().SetEquals(configured.Select(x => x.Id)))
                    return Result.Failure<ProgressEntryDto>(Invalid("planning.stage_weights_invalid"));
                var stageValues = input.Stages.ToDictionary(x => x.StageId, x => x.PctDone);
                entry = ProgressEntry.CreateStage(id, tenant.Current, activity.ProjectId, wpId, activity.Id, activity.ZoneId,
                    input.EntryDate, today, actor, configured.Select(x => new StageProgress(x.Id, x.WeightPct, stageValues[x.Id])).ToArray(), number);
            }
            db.ProgressEntries.Add(entry);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(entry));
        }
        catch (DomainRuleViolation ex) { await tx.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<ProgressEntryDto>(Invalid(ex.Code)); }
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
            decimal? verifiedQuantity = null;
            decimal? cumulative = null;
            decimal percentage;
            if (entry.Method == "quantity")
            {
                if (activity.PlannedQuantity is not > 0) return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_entry_invalid"));
                verifiedQuantity = input.VerifiedQty ?? entry.QuantityDone;
                cumulative = await db.ProgressEntries.Where(x => x.ActivityId == entry.ActivityId && x.Status == "verified")
                    .SumAsync(x => x.VerifiedQty ?? 0m, ct).ConfigureAwait(false) + verifiedQuantity;
                if (cumulative > activity.PlannedQuantity) return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_over_100"));
                percentage = decimal.Round(cumulative!.Value / activity.PlannedQuantity.Value * 100m, 4, MidpointRounding.AwayFromZero);
            }
            else if (entry.Method is "milestone" or "stage") percentage = entry.ReportedPct;
            else return Result.Failure<ProgressEntryDto>(Invalid("planning.progress_method_not_available"));
            entry.Verify(actor, verifiedQuantity, percentage);
            var rollup = await CalculateRollupAsync(entry, ct).ConfigureAwait(false);
            var evt = new ProgressVerifiedV1(entry.Id, entry.Version, entry.WorkPackageId, entry.ActivityId,
                entry.ZoneId, entry.EntryDate, verifiedQuantity, cumulative, entry.UnitCode, rollup.ActivityPct,
                rollup.Rollup.WorkPackagePercentages[entry.WorkPackageId], rollup.Rollup.ProjectPercentage, rollup.Rollup.WeightBasis,
                Today(), actor, false, false, null);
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
        catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct).ConfigureAwait(false); return Result.Failure<ProgressEntryDto>(Precondition()); }
    }

    private async Task<CalculatedProgressRollup> CalculateRollupAsync(ProgressEntry current, CancellationToken ct)
    {
        var verified = await db.ProgressEntries.AsNoTracking().Where(x => x.ProjectId == current.ProjectId && x.Status == "verified")
            .ToListAsync(ct).ConfigureAwait(false);
        verified.RemoveAll(x => x.Id == current.Id);
        verified.Add(current);
        var (rows, rollup) = await RollupAsync(current.ProjectId, verified, ct).ConfigureAwait(false);
        return new CalculatedProgressRollup(rollup, rows.Single(x => x.ActivityId == current.ActivityId).VerifiedPct);
    }

    private async Task<(ProgressRollupActivity[] Rows, ProgressRollupResult Result)> RollupAsync(
        Guid projectId, List<ProgressEntry> verified, CancellationToken ct)
    {
        var activities = await db.Activities.AsNoTracking().Where(x => x.ProjectId == projectId && !x.IsDeleted &&
            x.WorkPackageId != null && x.Type != ActivityType.Summary).ToListAsync(ct).ConfigureAwait(false);
        var methods = new Dictionary<Guid, string>();
        foreach (var wpId in activities.Select(x => x.WorkPackageId!.Value).Distinct())
        {
            var wp = await workPackages.FindAsync(projectId, wpId, ct).ConfigureAwait(false);
            if (wp is null) throw new DomainRuleViolation("planning.progress_rollup_invalid");
            methods[wpId] = wp.ProgressMethod;
        }
        var rows = activities.Select(activity =>
        {
            var method = methods[activity.WorkPackageId!.Value];
            var entries = verified.Where(x => x.ActivityId == activity.Id).ToArray();
            decimal pct;
            if (method == "quantity")
                pct = activity.PlannedQuantity is > 0
                    ? Math.Min(100m, entries.Sum(x => x.VerifiedQty ?? 0m) / activity.PlannedQuantity.Value * 100m) : 0m;
            else pct = entries.OrderByDescending(x => x.EntryDate).ThenByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id).Select(x => x.VerifiedPct ?? 0m).FirstOrDefault();
            return new ProgressRollupActivity(activity.Id, activity.WorkPackageId.Value, method, activity.UnitCode,
                activity.PlannedQuantity, activity.DurationDays, pct);
        }).ToArray();
        var weights = await budgets.GetAsync(projectId, ct).ConfigureAwait(false);
        return (rows, ProgressRollupCalculator.Calculate(rows, weights));
    }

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
        x.Method == "stage" ? x.StageLines.Select(line => new StageProgressDto(line.StageId, line.WeightPct, line.PctDone)).ToArray() : null);

    private sealed record CalculatedProgressRollup(ProgressRollupResult Rollup, decimal ActivityPct);
}
