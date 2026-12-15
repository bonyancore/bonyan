using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Contracts.Events;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Application;

/// <summary>
/// CSH-202: 13-week rolling cash forecast.
/// Spec 10 §3: opening + inflows - outflows = closing; shortfall when closing &lt; floor_amount.
/// Publishes <c>cash.forecast.refreshed.v1</c> after every generation, and
/// <c>cash.shortfall.detected.v1</c> when one or more weeks are in shortfall.
/// </summary>
public sealed class CashForecastService(
    CashDbContext db,
    IOutbox outbox,
    IClock clock) : ICashForecastService
{
    public async Task<CashForecastView> GetForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default)
    {
        var view = await BuildViewAsync(tenantId, projectId, startWeek, weeks, floorAmount, ct);

        // Publish outbox events in the same EF transaction (SaveChanges will flush them)
        PublishForecastEvents(tenantId, projectId, startWeek, floorAmount, view);
        await db.SaveChangesAsync(ct);

        return view;
    }

    public async Task<ConsolidatedForecastView> GetConsolidatedForecastAsync(
        Guid tenantId,
        IReadOnlyList<Guid> projectIds,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default)
    {
        var endDate = startWeek.AddDays(weeks * 7);

        var receivables = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                     && projectIds.Contains(r.ProjectId)
                     && !r.Received
                     && r.ExpectedDate >= startWeek
                     && r.ExpectedDate < endDate)
            .Select(r => new { r.ExpectedDate, r.AmountBase, r.ProbabilityPct })
            .ToListAsync(ct);

        var payables = await db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId
                     && projectIds.Contains(p.ProjectId)
                     && !p.Paid
                     && p.Status != PayableStatuses.Disputed
                     && p.DueDate >= startWeek
                     && p.DueDate < endDate)
            .Select(p => new { p.DueDate, p.AmountBase })
            .ToListAsync(ct);

        var positions = BuildPositions(startWeek, weeks, floorAmount,
            receivables.Select(r => (r.ExpectedDate, r.AmountBase, r.ProbabilityPct)).ToList(),
            payables.Select(p => (p.DueDate, p.AmountBase)).ToList());

        return new ConsolidatedForecastView(
            ProjectIds: projectIds,
            StartWeek: startWeek,
            Weeks: weeks,
            Positions: positions,
            LowestBalance: positions.Count > 0 ? positions.Min(p => p.ClosingBalance) : 0,
            DeficitWeeks: positions.Count(p => p.IsShortfall));
    }

    // ── Internals ─────────────────────────────────────────────────────────────

    private async Task<CashForecastView> BuildViewAsync(
        Guid tenantId, Guid projectId,
        DateOnly startWeek, int weeks, decimal floorAmount,
        CancellationToken ct)
    {
        var endDate = startWeek.AddDays(weeks * 7);

        var receivables = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                     && r.ProjectId == projectId
                     && !r.Received
                     && r.ExpectedDate >= startWeek
                     && r.ExpectedDate < endDate)
            .Select(r => new { r.ExpectedDate, r.AmountBase, r.ProbabilityPct })
            .ToListAsync(ct);

        var payables = await db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId
                     && p.ProjectId == projectId
                     && !p.Paid
                     && p.Status != PayableStatuses.Disputed
                     && p.DueDate >= startWeek
                     && p.DueDate < endDate)
            .Select(p => new { p.DueDate, p.AmountBase })
            .ToListAsync(ct);

        var positions = BuildPositions(startWeek, weeks, floorAmount,
            receivables.Select(r => (r.ExpectedDate, r.AmountBase, r.ProbabilityPct)).ToList(),
            payables.Select(p => (p.DueDate, p.AmountBase)).ToList());

        return new CashForecastView(
            ProjectId: projectId,
            StartWeek: startWeek,
            Weeks: weeks,
            Positions: positions,
            LowestBalance: positions.Count > 0 ? positions.Min(p => p.ClosingBalance) : 0,
            DeficitWeeks: positions.Count(p => p.IsShortfall),
            GeneratedAt: DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }

    private void PublishForecastEvents(
        Guid tenantId, Guid projectId,
        DateOnly startWeek, decimal floorAmount,
        CashForecastView view)
    {
        // Always publish refresh event
        outbox.Publish(
            new ForecastRefreshedV1(
                ProjectId: projectId,
                StartWeek: startWeek,
                Weeks: view.Weeks,
                LowestBalance: view.LowestBalance,
                DeficitWeeks: view.DeficitWeeks,
                GeneratedAt: view.GeneratedAt),
            projectId: projectId);

        // Publish shortfall event only when at least one week is in deficit
        if (view.DeficitWeeks > 0)
        {
            var firstShortfall = view.Positions.First(p => p.IsShortfall);
            outbox.Publish(
                new ShortfallDetectedV1(
                    ProjectId: projectId,
                    StartWeek: startWeek,
                    ShortfallWeekCount: view.DeficitWeeks,
                    LowestBalance: view.LowestBalance,
                    FirstShortfallWeek: firstShortfall.WeekStarting,
                    FloorAmount: floorAmount),
                projectId: projectId);
        }
    }

    private static List<WeeklyCashPosition> BuildPositions(
        DateOnly startWeek,
        int weeks,
        decimal floorAmount,
        List<(DateOnly Date, decimal Amount, int ProbabilityPct)> receivables,
        List<(DateOnly Date, decimal Amount)> payables)
    {
        var positions = new List<WeeklyCashPosition>(weeks);
        var runningBalance = 0m;

        for (int w = 0; w < weeks; w++)
        {
            var weekStart = startWeek.AddDays(w * 7);
            var weekEnd = weekStart.AddDays(6);

            var inflows = receivables
                .Where(r => r.Date >= weekStart && r.Date <= weekEnd)
                .Sum(r => r.Amount * r.ProbabilityPct / 100m);

            var outflows = payables
                .Where(p => p.Date >= weekStart && p.Date <= weekEnd)
                .Sum(p => p.Amount);

            var closing = runningBalance + inflows - outflows;
            var isShortfall = closing < floorAmount;

            var nearTermInflows = receivables
                .Where(r => r.Date > weekEnd && r.Date <= weekEnd.AddDays(14) && r.ProbabilityPct >= 70)
                .Sum(r => r.Amount * r.ProbabilityPct / 100m);

            decimal shortfallProbability = 0m;
            if (isShortfall)
            {
                var gap = floorAmount - closing;
                shortfallProbability = nearTermInflows >= gap ? 0.2m : 0.8m;
            }

            positions.Add(new WeeklyCashPosition(
                WeekNumber: w + 1,
                WeekStarting: weekStart,
                OpeningBalance: runningBalance,
                ExpectedInflows: inflows,
                ExpectedOutflows: outflows,
                ClosingBalance: closing,
                ShortfallProbability: shortfallProbability,
                IsShortfall: isShortfall));

            runningBalance = closing;
        }

        return positions;
    }
}
