using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Domain.Contracts;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Places a revenue certification in the cost period calendar with the same rules and row lock as
/// <c>LedgerWriter</c> (CST-205/CST-202): resolve the natural month, lock the period row
/// <c>FOR SHARE</c>, re-resolve if a close won the race, and honour the tenant's late-posting policy.
/// </summary>
internal static class RevenuePeriodPlacement
{
    public static async Task<RevenuePostingPlacement> PlaceAsync(
        CostDbContext db,
        ICostPeriodGuard guard,
        Guid tenantId,
        Guid projectId,
        DateOnly postingDate,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var resolution = await guard
                .ResolvePostingPeriodAsync(projectId, postingDate, cancellationToken)
                .ConfigureAwait(false);

            if (resolution.IsSuspended)
            {
                return new RevenuePostingPlacement(
                    resolution.PeriodId,
                    postingDate,
                    IsLatePosting: true,
                    IsSuspended: true);
            }

            var periodId = await EnsurePeriodRowAsync(
                db, tenantId, projectId, resolution.Period, resolution.PeriodId, cancellationToken)
                .ConfigureAwait(false);

            var (lockedId, status) = await LockPeriodAsync(db, periodId, cancellationToken)
                .ConfigureAwait(false);

            if (status is "open" or "reopened")
            {
                return new RevenuePostingPlacement(
                    lockedId,
                    resolution.IsLatePosting ? postingDate : null,
                    resolution.IsLatePosting,
                    IsSuspended: false);
            }
        }

        throw new DomainRuleViolation(CostErrorCodes.PeriodClosed);
    }

    private static async Task<Guid> EnsurePeriodRowAsync(
        CostDbContext db,
        Guid tenantId,
        Guid projectId,
        CostPeriodKey key,
        Guid? resolvedId,
        CancellationToken cancellationToken)
    {
        if (resolvedId is { } existing)
        {
            return existing;
        }

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO cost.cost_periods
                (id, tenant_id, project_id, year, month, status, snapshot_version, created_at, updated_at)
            VALUES
                ({Guid.CreateVersion7()}, {tenantId}, {projectId}, {key.Year}, {key.Month},
                 'open', 0, now(), now())
            ON CONFLICT (tenant_id, project_id, year, month) DO NOTHING
            """, cancellationToken).ConfigureAwait(false);

        return await db.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value"
                FROM cost.cost_periods
                WHERE tenant_id = {tenantId}
                  AND project_id = {projectId}
                  AND year = {key.Year}
                  AND month = {key.Month}
                """)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<(Guid Id, string Status)> LockPeriodAsync(
        CostDbContext db,
        Guid periodId,
        CancellationToken cancellationToken)
    {
        var probe = await db.Database
            .SqlQuery<string>($"""
                SELECT (id::text || '|' || status) AS "Value"
                FROM cost.cost_periods
                WHERE id = {periodId}
                FOR SHARE
                """)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);

        var separator = probe.IndexOf('|', StringComparison.Ordinal);

        return (Guid.Parse(probe[..separator]), probe[(separator + 1)..]);
    }
}
