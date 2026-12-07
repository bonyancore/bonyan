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
}
