using Construction.Reporting.Core.Domain;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure;

internal sealed class ExceptionRuleLoader(ReportingDbContext db)
{
    public async Task<IReadOnlyDictionary<string, EffectiveExceptionRule>> LoadForProjectAsync(
        Guid projectId,
        CancellationToken ct = default)
    {
        var tenantRows = await db.ExceptionRules
            .AsNoTracking()
            .Select(x => new TenantRuleConfig(x.RuleCode, x.IsEnabled, x.Threshold1, x.Threshold2))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var projectRows = await db.ExceptionRuleOverrides
            .AsNoTracking()
            .Where(x => x.ProjectId == projectId)
            .Select(x => new ProjectRuleOverrideConfig(x.RuleCode, x.IsEnabled, x.Threshold1, x.Threshold2, x.Reason))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return ExceptionRules.Resolve(tenantRows, projectRows);
    }

    public async Task<IReadOnlyList<TenantRuleConfig>> LoadTenantRulesAsync(CancellationToken ct = default) =>
        await db.ExceptionRules
            .AsNoTracking()
            .Select(x => new TenantRuleConfig(x.RuleCode, x.IsEnabled, x.Threshold1, x.Threshold2))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public async Task<ILookup<Guid, ProjectRuleOverrideConfig>> LoadProjectOverridesAsync(
        IReadOnlyCollection<Guid> projectIds,
        CancellationToken ct = default)
    {
        if (projectIds.Count == 0)
        {
            return Enumerable.Empty<(Guid ProjectId, ProjectRuleOverrideConfig Config)>()
                .ToLookup(x => x.ProjectId, x => x.Config);
        }

        var rows = await db.ExceptionRuleOverrides
            .AsNoTracking()
            .Where(x => projectIds.Contains(x.ProjectId))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows.ToLookup(
            x => x.ProjectId,
            x => new ProjectRuleOverrideConfig(x.RuleCode, x.IsEnabled, x.Threshold1, x.Threshold2, x.Reason));
    }
}
