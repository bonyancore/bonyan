using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Tasks;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Planning records referenced by Platform tasks.</summary>
internal sealed class PlanningTaskSourceTitleProvider(PlanningDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("planning.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var tenant = new TenantId(tenantId);

        var requestIds = Ids(refs, "planning.site_request");
        if (requestIds.Length > 0)
        {
            var rows = await db.SiteRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && requestIds.Contains(x.Id))
                .Select(x => new { x.Id, x.RequestNo }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("planning.site_request", row.Id)] =
                    new TaskSourceTitle(row.RequestNo, $"Site request {row.RequestNo}");
            }
        }

        var reportIds = Ids(refs, "planning.daily_report");
        if (reportIds.Length > 0)
        {
            var rows = await db.DailyReports.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && reportIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ReportNo }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("planning.daily_report", row.Id)] =
                    new TaskSourceTitle(row.ReportNo, $"Daily report {row.ReportNo}");
            }
        }

        return result;
    }

    private static Guid[] Ids(IReadOnlyCollection<TaskSourceRef> refs, string entityType) =>
        refs.Where(r => string.Equals(r.EntityType, entityType, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
}
