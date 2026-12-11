using Construction.Core.Core.Application;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Readiness;

internal static class ReadinessCache
{
    /// <summary>Replaces the cached rows of a project with a fresh evaluation. The caller saves.</summary>
    public static async Task StageAsync(
        CoreDbContext db, TenantId tenantId, Guid projectId, ReadinessResult result,
        DateTimeOffset evaluatedAt, CancellationToken ct)
    {
        var existing = await db.ProjectReadinessChecks
            .Where(c => c.ProjectId == projectId)
            .ToDictionaryAsync(c => c.CheckKey, ct)
            .ConfigureAwait(false);

        foreach (var (provider, check) in result.Checks)
        {
            var parameters = check.Params?.RootElement.GetRawText();
            if (existing.Remove(check.CheckKey, out var row))
            {
                row.Update(provider, check.StepKey, check.Severity, check.Result,
                    check.MessageCode, parameters, evaluatedAt);
            }
            else
            {
                db.ProjectReadinessChecks.Add(ProjectReadinessCheck.Create(
                    Guid.CreateVersion7(), tenantId, projectId, check.CheckKey, provider, check.StepKey,
                    check.Severity, check.Result, check.MessageCode, parameters, evaluatedAt));
            }
        }

        db.ProjectReadinessChecks.RemoveRange(existing.Values);
    }

    /// <summary>
    /// Spec 02 §4.2.4: a step is complete when all its blockers pass; warnings do not hold it back.
    /// Skipped and already complete steps are left alone. The caller saves.
    /// </summary>
    public static async Task CompleteStepsAsync(
        CoreDbContext db, TenantId tenantId, Guid projectId, ReadinessResult result,
        Guid actorId, DateTimeOffset at, CancellationToken ct)
    {
        var ready = result.Checks
            .Where(c => c.Check.Severity == ReadinessSeverities.Blocker)
            .GroupBy(c => c.Check.StepKey)
            .Where(g => g.Any(c => c.Check.Result == ReadinessResults.Pass)
                        && g.All(c => c.Check.Result != ReadinessResults.Fail))
            .Select(g => g.Key)
            .ToList();
        if (ready.Count == 0)
        {
            return;
        }

        var steps = await db.ProjectSetupSteps
            .Where(s => s.ProjectId == projectId)
            .ToDictionaryAsync(s => s.StepKey, ct)
            .ConfigureAwait(false);

        foreach (var key in ready)
        {
            if (!steps.TryGetValue(key, out var step))
            {
                step = ProjectSetupStep.Create(Guid.CreateVersion7(), tenantId, projectId, key);
                db.ProjectSetupSteps.Add(step);
            }

            if (step.Status is not (SetupStepStatuses.Complete or SetupStepStatuses.Skipped))
            {
                step.Complete(actorId, at);
            }
        }
    }
}
