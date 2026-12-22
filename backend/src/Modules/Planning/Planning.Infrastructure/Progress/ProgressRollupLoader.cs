using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Progress;

/// <summary>Loads project activities and progress entries for verified or reported roll-up calculations.</summary>
internal sealed class ProgressRollupLoader(
    PlanningDbContext db,
    IWorkPackageDirectory workPackages,
    IApprovedBudgetWeights budgets)
{
    public async Task<(ProgressRollupActivity[] Rows, ProgressRollupResult Result)> RollupAsync(
        Guid projectId,
        IReadOnlyCollection<ProgressEntry> entries,
        bool verifiedOnly,
        CancellationToken ct)
    {
        var activities = await db.Activities.AsNoTracking()
            .Where(x => x.ProjectId == projectId && !x.IsDeleted && x.WorkPackageId != null &&
                        x.Type != ActivityType.Summary)
            .ToListAsync(ct).ConfigureAwait(false);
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
            var matching = entries.Where(x => x.ActivityId == activity.Id &&
                (!verifiedOnly || x.Status == "verified")).ToArray();
            decimal pct;
            if (method == "quantity")
                pct = activity.PlannedQuantity is > 0
                    ? Math.Min(100m, matching.Sum(x => verifiedOnly ? x.VerifiedQty ?? 0m : x.QuantityDone ?? 0m) /
                        activity.PlannedQuantity.Value * 100m)
                    : 0m;
            else
                pct = matching.OrderByDescending(x => x.EntryDate).ThenByDescending(x => x.CreatedAt)
                    .ThenByDescending(x => x.Id)
                    .Select(x => verifiedOnly ? x.VerifiedPct ?? 0m : x.ReportedPct).FirstOrDefault();
            return new ProgressRollupActivity(activity.Id, activity.WorkPackageId.Value, method, activity.UnitCode,
                activity.PlannedQuantity, activity.DurationDays, pct);
        }).ToArray();
        var weights = await budgets.GetAsync(projectId, ct).ConfigureAwait(false);
        return (rows, ProgressRollupCalculator.Calculate(rows, weights));
    }
}
