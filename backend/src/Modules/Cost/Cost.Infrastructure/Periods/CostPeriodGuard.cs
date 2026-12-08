using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Application.Periods;
using Construction.Cost.Core.Domain.Periods;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Periods;

/// <summary>
/// The synchronous posting gate (CST-205). Every cost posting calls this inside its own transaction,
/// so a posting cannot land in a closed period by going around the API. A month with no period row
/// counts as open: periods are created lazily, and the absence of a row must not block a legitimate
/// posting.
/// </summary>
internal sealed class CostPeriodGuard(
    CostDbContext db,
    ITenantTimeZone tenantTimeZone,
    ITenantContext tenantContext) : ICostPeriodGuard
{
    public async Task<bool> IsOpenAsync(
        Guid projectId,
        DateOnly postingDate,
        CancellationToken cancellationToken = default)
    {
        var resolution = await ResolvePostingPeriodAsync(projectId, postingDate, cancellationToken)
            .ConfigureAwait(false);

        return !resolution.IsSuspended;
    }

    public async Task<PostingPeriodResolution> ResolvePostingPeriodAsync(
        Guid projectId,
        DateOnly postingDate,
        CancellationToken cancellationToken = default)
    {
        var timeZoneId = await tenantTimeZone.GetTimeZoneIdAsync(cancellationToken).ConfigureAwait(false);
        var naturalKey = PeriodKey.FromInstant(ToInstant(postingDate), timeZoneId);
        var policy = await ReadPolicyAsync(cancellationToken).ConfigureAwait(false);

        var natural = await FindAsync(projectId, naturalKey, cancellationToken).ConfigureAwait(false);

        if (natural is null || natural.IsOpen)
        {
            return new PostingPeriodResolution(
                natural?.Id,
                ToContract(naturalKey),
                IsLatePosting: false,
                IsSuspended: false,
                ToContract(policy));
        }

        // The natural period is closed. Apply the tenant's policy.
        if (policy == LatePostingPolicy.Suspend)
        {
            return new PostingPeriodResolution(
                natural.Id,
                ToContract(naturalKey),
                IsLatePosting: true,
                IsSuspended: true,
                CostLatePostingPolicy.Suspend);
        }

        var target = await FindEarliestOpenAsync(projectId, naturalKey, cancellationToken)
            .ConfigureAwait(false);

        return new PostingPeriodResolution(
            target?.Id,
            ToContract(target?.Key ?? naturalKey.Next()),
            IsLatePosting: true,
            IsSuspended: false,
            CostLatePostingPolicy.RollForward);
    }

    /// <summary>
    /// The earliest open month at or after <paramref name="from"/>. A month with no row is open, so the
    /// search stops at the first month that either has no row or is open.
    /// </summary>
    private async Task<CostPeriod?> FindEarliestOpenAsync(
        Guid projectId, PeriodKey from, CancellationToken cancellationToken)
    {
        var rows = await db.Periods
            .AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Year >= from.Year)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byKey = rows.ToDictionary(p => p.Key);

        var candidate = from;

        // Bound the walk so a pathological tenant cannot spin here; 120 months is a decade.
        for (var step = 0; step < 120; step++)
        {
            if (!byKey.TryGetValue(candidate, out var period) || period.IsOpen)
            {
                return period;
            }

            candidate = candidate.Next();
        }

        return null;
    }

    private Task<CostPeriod?> FindAsync(
        Guid projectId, PeriodKey key, CancellationToken cancellationToken) =>
        db.Periods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.ProjectId == projectId && p.Year == key.Year && p.Month == key.Month,
                cancellationToken);

    private async Task<LatePostingPolicy> ReadPolicyAsync(CancellationToken cancellationToken)
    {
        if (!tenantContext.HasTenant)
        {
            return LatePostingPolicy.RollForward;
        }

        var settings = await db.Settings
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return settings?.LatePostingPolicy ?? LatePostingPolicy.RollForward;
    }

    private static DateTimeOffset ToInstant(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static CostPeriodKey ToContract(PeriodKey key) => new(key.Year, key.Month);

    private static CostLatePostingPolicy ToContract(LatePostingPolicy policy) =>
        policy == LatePostingPolicy.Suspend
            ? CostLatePostingPolicy.Suspend
            : CostLatePostingPolicy.RollForward;
}
