using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Application;

/// <summary>
/// CSH-202: 13-week rolling cash forecast.
/// Spec 10 §3: opening + inflows - outflows = closing; shortfall when closing &lt; floor_amount.
/// Inflows are probability-weighted (expected value = amount × probability_pct / 100).
/// </summary>
public sealed class CashForecastService(CashDbContext db, IClock clock) : ICashForecastService
{
    public async Task<CashForecastView> GetForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default)
    {
        var endDate = startWeek.AddDays(weeks * 7);

        // Load open receivables and payables in the forecast window
        var receivables = await db.Receivables
            .Where(r => r.TenantId == tenantId
                        && r.ProjectId == projectId
                        && !r.Received
                        && r.ExpectedDate >= startWeek
                        && r.ExpectedDate < endDate)
            .Select(r => new { r.ExpectedDate, r.AmountBase, r.ProbabilityPct })
            .ToListAsync(ct);

        var payables = await db.Payables
            .Where(p => p.TenantId == tenantId
                        && p.ProjectId == projectId
                        && !p.Paid
                        && p.DueDate >= startWeek
                        && p.DueDate < endDate)
            .Select(p => new { p.DueDate, p.AmountBase })
            .ToListAsync(ct);

        var positions = BuildPositions(startWeek, weeks, floorAmount, receivables
            .Select(r => (r.ExpectedDate, r.AmountBase, r.ProbabilityPct))
            .ToList(), payables
            .Select(p => (p.DueDate, p.AmountBase))
            .ToList());

        return new CashForecastView(
            ProjectId: projectId,
            StartWeek: startWeek,
            Weeks: weeks,
            Positions: positions,
            LowestBalance: positions.Count > 0 ? positions.Min(p => p.ClosingBalance) : 0,
            DeficitWeeks: positions.Count(p => p.IsShortfall),
            GeneratedAt: DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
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
            .Where(r => r.TenantId == tenantId
                        && projectIds.Contains(r.ProjectId)
                        && !r.Received
                        && r.ExpectedDate >= startWeek
                        && r.ExpectedDate < endDate)
            .Select(r => new { r.ExpectedDate, r.AmountBase, r.ProbabilityPct })
            .ToListAsync(ct);

        var payables = await db.Payables
            .Where(p => p.TenantId == tenantId
                        && projectIds.Contains(p.ProjectId)
                        && !p.Paid
                        && p.DueDate >= startWeek
                        && p.DueDate < endDate)
            .Select(p => new { p.DueDate, p.AmountBase })
            .ToListAsync(ct);

        var positions = BuildPositions(startWeek, weeks, floorAmount, receivables
            .Select(r => (r.ExpectedDate, r.AmountBase, r.ProbabilityPct))
            .ToList(), payables
            .Select(p => (p.DueDate, p.AmountBase))
            .ToList());

        return new ConsolidatedForecastView(
            ProjectIds: projectIds,
            StartWeek: startWeek,
            Weeks: weeks,
            Positions: positions,
            LowestBalance: positions.Count > 0 ? positions.Min(p => p.ClosingBalance) : 0,
            DeficitWeeks: positions.Count(p => p.IsShortfall));
    }

    // ── Core algorithm ────────────────────────────────────────────────────────

    private static List<WeeklyCashPosition> BuildPositions(
        DateOnly startWeek,
        int weeks,
        decimal floorAmount,
        List<(DateOnly Date, decimal Amount, int ProbabilityPct)> receivables,
        List<(DateOnly Date, decimal Amount)> payables)
    {
        var positions = new List<WeeklyCashPosition>(weeks);
        var runningBalance = 0m; // opening balance for first week (no historical data yet)

        for (int w = 0; w < weeks; w++)
        {
            var weekStart = startWeek.AddDays(w * 7);
            var weekEnd = weekStart.AddDays(6);

            // Probability-weighted inflows (expected value)
            var inflows = receivables
                .Where(r => r.Date >= weekStart && r.Date <= weekEnd)
                .Sum(r => r.Amount * r.ProbabilityPct / 100m);

            // Full outflows (not probability-weighted — obligations are certain)
            var outflows = payables
                .Where(p => p.Date >= weekStart && p.Date <= weekEnd)
                .Sum(p => p.Amount);

            var closing = runningBalance + inflows - outflows;
            var isShortfall = closing < floorAmount; // Spec 10: shortfall even if positive but < floor

            // Shortfall probability: simplified heuristic
            // High risk (0.8) if closing < floor with no high-probability inflows in next 2 weeks
            var nearTermInflows = receivables
                .Where(r => r.Date > weekEnd && r.Date <= weekEnd.AddDays(14) && r.ProbabilityPct >= 70)
                .Sum(r => r.Amount * r.ProbabilityPct / 100m);

            decimal shortfallProbability = 0m;
            if (isShortfall)
            {
                var shortfallAmount = floorAmount - closing;
                shortfallProbability = nearTermInflows >= shortfallAmount ? 0.2m : 0.8m;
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
