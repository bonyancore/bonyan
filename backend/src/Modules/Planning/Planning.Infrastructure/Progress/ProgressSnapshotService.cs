using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Core.Application.Progress;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Progress;

public sealed class ProgressSnapshotService(
    PlanningDbContext db,
    ITenantContext tenant,
    IProjectContext projects,
    IWorkPackageDirectory workPackages,
    IApprovedBudgetWeights budgets,
    IPlannedProgressQuery plannedProgress,
    IClock clock) : IProgressSnapshotService, IProgressCurveQuery
{
    public async Task<Result> CaptureAsync(Guid projectId, DateOnly date, CancellationToken ct = default)
    {
        if (!tenant.HasTenant || projectId == Guid.Empty || date == default)
            return Result.Failure(InvalidSnapshot());
        try
        {
            var entries = await db.ProgressEntries.AsNoTracking()
                .Where(x => x.ProjectId == projectId && (x.Status == "entered" || x.Status == "verified"))
                .ToListAsync(ct).ConfigureAwait(false);
            var loader = new ProgressRollupLoader(db, workPackages, budgets);
            var reported = (await loader.RollupAsync(projectId, entries, verifiedOnly: false, ct).ConfigureAwait(false)).Result;
            var verified = (await loader.RollupAsync(projectId, entries, verifiedOnly: true, ct).ConfigureAwait(false)).Result;
            var plannedPct = await plannedProgress.GetPlannedPercentAsync(projectId, date, null, ct).ConfigureAwait(false);

            var snapshot = await db.ProgressSnapshots
                .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.SnapshotDate == date, ct).ConfigureAwait(false);
            if (snapshot is null)
            {
                snapshot = ProgressSnapshot.Create(Guid.CreateVersion7(), tenant.Current, projectId, date,
                    plannedPct, reported.ProjectPercentage, verified.ProjectPercentage);
                db.ProgressSnapshots.Add(snapshot);
            }
            else
            {
                snapshot.Update(plannedPct, reported.ProjectPercentage, verified.ProjectPercentage);
            }
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }
        catch (DomainRuleViolation exception)
        {
            db.ChangeTracker.Clear();
            return Result.Failure(Error.Validation(exception.Code, PlanningErrorCodes.English(exception.Code)));
        }
    }

    public async Task<int> CaptureDailyAsync(CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return 0;
        var date = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var projectIds = await db.Schedules.AsNoTracking().Select(x => x.ProjectId).Distinct()
            .ToListAsync(ct).ConfigureAwait(false);
        var captured = 0;
        foreach (var projectId in projectIds)
        {
            var result = await CaptureAsync(projectId, date, ct).ConfigureAwait(false);
            if (result.IsSuccess) captured++;
        }
        return captured;
    }

    public async Task<Result<IReadOnlyList<ProgressCurvePointDto>>> GetCurveAsync(
        Guid projectId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var access = await projects.EnsureAccessAsync(projectId, false, PlanningPermissions.ProgressView, ct)
            .ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<IReadOnlyList<ProgressCurvePointDto>>(access.Error);
        var points = await db.ProgressSnapshots.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.SnapshotDate >= from && x.SnapshotDate <= to)
            .OrderBy(x => x.SnapshotDate)
            .Select(x => new ProgressCurvePointDto(x.SnapshotDate, x.PlannedPct, x.ReportedPct, x.VerifiedPct))
            .ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<ProgressCurvePointDto>>(points);
    }

    private static Error InvalidSnapshot() => Error.Validation("planning.progress_snapshot_invalid",
        PlanningErrorCodes.English("planning.progress_snapshot_invalid"));
}
