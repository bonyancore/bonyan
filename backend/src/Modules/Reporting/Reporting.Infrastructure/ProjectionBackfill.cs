using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Planning.Contracts;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure;

/// <summary>
/// Fills the read models of a project that existed before they did, once, the first time its report is
/// asked for. Only missing values are written, so whatever an event already projected stays.
/// </summary>
internal sealed class ProjectionBackfill(
    ReportingDbContext db,
    ITenantContext tenant,
    IProjectReportSource core,
    IVerifiedProgressQuery progress,
    IClock clock)
{
    public async Task RunAsync(Guid projectId, CancellationToken ct)
    {
        var source = await core.GetAsync(projectId, ct).ConfigureAwait(false);
        if (source is null)
            return;

        var verified = await progress.GetAsync(projectId, ct).ConfigureAwait(false);
        var tenantId = tenant.Current.Value;
        var now = clock.UtcNow.ToUniversalTime();

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var projectPct = verified?.ProjectPct / 100m;
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO reporting.rm_project (tenant_id, project_id, code, name_ar, status, currency, actual_pct, as_of, backfilled_at)
            VALUES ({tenantId}, {projectId}, {source.Code}, {source.NameAr}, {source.Status}, {source.ContractCurrency}, {projectPct}, {now}, {now})
            ON CONFLICT (tenant_id, project_id) DO UPDATE SET
                code = coalesce(reporting.rm_project.code, excluded.code),
                name_ar = coalesce(reporting.rm_project.name_ar, excluded.name_ar),
                status = coalesce(reporting.rm_project.status, excluded.status),
                currency = coalesce(reporting.rm_project.currency, excluded.currency),
                actual_pct = coalesce(reporting.rm_project.actual_pct, excluded.actual_pct),
                backfilled_at = excluded.backfilled_at;
            """, ct).ConfigureAwait(false);

        foreach (var wp in source.WorkPackages)
        {
            decimal? pct = verified is not null && verified.WorkPackagePct.TryGetValue(wp.Id, out var value) ? value / 100m : null;
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO reporting.rm_trade_scorecard (tenant_id, project_id, work_package_id, code, name_ar, is_archived, actual_pct, as_of)
                VALUES ({tenantId}, {projectId}, {wp.Id}, {wp.Code}, {wp.NameAr}, {wp.IsArchived}, {pct}, {now})
                ON CONFLICT (tenant_id, project_id, work_package_id) DO UPDATE SET
                    code = coalesce(reporting.rm_trade_scorecard.code, excluded.code),
                    name_ar = coalesce(reporting.rm_trade_scorecard.name_ar, excluded.name_ar),
                    is_archived = reporting.rm_trade_scorecard.is_archived OR excluded.is_archived,
                    actual_pct = coalesce(reporting.rm_trade_scorecard.actual_pct, excluded.actual_pct);
                """, ct).ConfigureAwait(false);
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }
}
