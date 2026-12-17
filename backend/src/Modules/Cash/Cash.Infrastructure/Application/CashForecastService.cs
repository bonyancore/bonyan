using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Contracts.Events;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Application;

/// <summary>
/// CSH-202: 13-week rolling cash forecast.
/// Spec 10 §3: opening + inflows - outflows = closing; shortfall when closing &lt; floor_amount.
/// GetForecastAsync / GetConsolidatedForecastAsync are strictly read-only.
/// RefreshForecastAsync publishes <c>cash.forecast.refreshed.v1</c> and, when one or more weeks are
/// in shortfall, <c>cash.shortfall.detected.v1</c> through an outbox writer bound to
/// <see cref="CashDbContext"/>, inside one PostgreSQL transaction with a per-tenant/project advisory
/// lock so concurrent refresh runs for the same forecast are serialized.
///
/// BR-CSH-06: opening balance comes from <c>cash.forecast_settings.opening_balance_amount</c>;
/// when no settings row exists the forecast starts from 0 and reports the
/// <c>cash.opening_balance_missing</c> warning.
/// BR-CSH-05: the conservative view defers medium/low-confidence inflows by 14 days and reports the
/// conservative minimum balance, first deficit week and deficit amount.
/// </summary>
public sealed class CashForecastService(
    CashDbContext db,
    ITenantContext tenantContext,
    IClock clock) : ICashForecastService
{
    public const string OpeningBalanceMissingWarning = "cash.opening_balance_missing";
    public const string OpeningBalanceSourceSettings = "settings";
    public const string OpeningBalanceSourceMissing = "missing";
    private const int ConservativeDelayDays = 14;

    public async Task<CashForecastView> GetForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default)
    {
        var inputs = await LoadInputsAsync(tenantId, projectId, startWeek, weeks, ct)
            .ConfigureAwait(false);
        var snapshot = await db.ForecastSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ProjectId == projectId, ct)
            .ConfigureAwait(false);
        return BuildView(projectId, startWeek, weeks, floorAmount, inputs, clock.UtcNow, snapshot);
    }

    public async Task<CashForecastView> RefreshForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks = 13,
        decimal floorAmount = 0,
        CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            // Serialize concurrent refreshes for the same tenant/project across processes for the
            // duration of this transaction. The lock is released on commit or rollback.
            var lockKey = $"cash.forecast.refresh:{tenantId:N}:{projectId:N}";
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext({0}))", [lockKey], ct).ConfigureAwait(false);

            // Capture the Dirty marker before calculation. If a newer Dirty version is committed
            // while the forecast is being computed, the concurrency token on Version makes the
            // consume fail and rolls back the whole refresh, leaving the newer signal pending.
            var pendingDirty = await db.ForecastDirtyStates
                .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.ProjectId == projectId, ct)
                .ConfigureAwait(false);
            var consumedDirtyVersion = pendingDirty?.Version;

            var inputs = await LoadInputsAsync(tenantId, projectId, startWeek, weeks, ct)
                .ConfigureAwait(false);
            var refreshedAt = clock.UtcNow;
            var fingerprint = ComputeInputFingerprint(startWeek, weeks, floorAmount, inputs);
            var snapshot = await db.ForecastSnapshots
                .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ProjectId == projectId, ct)
                .ConfigureAwait(false);
            if (snapshot is null)
            {
                snapshot = ForecastSnapshot.Create(
                    tenantId, projectId, fingerprint, consumedDirtyVersion,
                    refreshedAt, startWeek, weeks, floorAmount);
                db.ForecastSnapshots.Add(snapshot);
            }
            else
            {
                snapshot.RecordSuccess(
                    fingerprint, consumedDirtyVersion, refreshedAt, startWeek, weeks, floorAmount);
            }

            var view = BuildView(
                projectId, startWeek, weeks, floorAmount, inputs, refreshedAt, snapshot);
            PublishForecastEvents(tenantId, projectId, startWeek, floorAmount, view);

            if (pendingDirty is not null)
            {
                pendingDirty.Consume();
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return view;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<bool> RefreshDirtyForecastAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly startWeek,
        int weeks,
        decimal floorAmount,
        DateTimeOffset dueBefore,
        long expectedDirtyVersion,
        CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var lockKey = $"cash.forecast.refresh:{tenantId:N}:{projectId:N}";
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext({0}))", [lockKey], ct).ConfigureAwait(false);

            var dirty = await db.ForecastDirtyStates
                .FirstOrDefaultAsync(d => d.TenantId == tenantId
                    && d.ProjectId == projectId
                    && d.Version == expectedDirtyVersion
                    && d.DirtySince <= dueBefore, ct)
                .ConfigureAwait(false);
            if (dirty is null)
            {
                await tx.RollbackAsync(ct).ConfigureAwait(false);
                return false;
            }

            var consumedDirtyVersion = dirty.Version;
            var inputs = await LoadInputsAsync(tenantId, projectId, startWeek, weeks, ct)
                .ConfigureAwait(false);
            var refreshedAt = clock.UtcNow;
            var fingerprint = ComputeInputFingerprint(startWeek, weeks, floorAmount, inputs);
            var snapshot = await db.ForecastSnapshots
                .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ProjectId == projectId, ct)
                .ConfigureAwait(false);
            if (snapshot is null)
            {
                snapshot = ForecastSnapshot.Create(
                    tenantId, projectId, fingerprint, consumedDirtyVersion,
                    refreshedAt, startWeek, weeks, floorAmount);
                db.ForecastSnapshots.Add(snapshot);
            }
            else
            {
                snapshot.RecordSuccess(
                    fingerprint, consumedDirtyVersion, refreshedAt, startWeek, weeks, floorAmount);
            }

            var view = BuildView(
                projectId, startWeek, weeks, floorAmount, inputs, refreshedAt, snapshot);
            PublishForecastEvents(tenantId, projectId, startWeek, floorAmount, view);
            dirty.Consume();
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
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

        var settings = await db.ForecastSettings
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && projectIds.Contains(s.ProjectId))
            .Select(s => new { s.ProjectId, s.OpeningBalanceAmount })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var openingBalance = settings.Sum(s => s.OpeningBalanceAmount);
        var configured = settings.Count == projectIds.Distinct().Count();
        var warnings = new List<string>();
        var source = OpeningBalanceSourceSettings;
        if (settings.Count == 0)
        {
            source = OpeningBalanceSourceMissing;
            warnings.Add(OpeningBalanceMissingWarning);
        }
        else if (!configured)
        {
            source = "partial";
            warnings.Add(OpeningBalanceMissingWarning);
        }

        var receivables = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                     && projectIds.Contains(r.ProjectId)
                     && !r.Received
                     && r.ExpectedDate >= startWeek
                     && r.ExpectedDate < endDate)
            .Select(r => new { r.Id, r.SourceType, r.SourceId, r.ExpectedDate, r.AmountBase, r.ProbabilityPct, r.Confidence })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var payablesRaw = await db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId
                     && projectIds.Contains(p.ProjectId)
                     && !p.Paid
                     && p.Status != PayableStatuses.Disputed
                     && p.Status != PayableStatuses.Cancelled
                     && p.DueDate >= startWeek
                     && p.DueDate < endDate)
            .Select(p => new { p.DueDate, p.AmountBase, p.PaidAmountBase })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var payables = payablesRaw
            .Select(p => (p.DueDate, RemainingAmountBase: Math.Max(0m, p.AmountBase - (p.PaidAmountBase ?? 0m))))
            .Where(p => p.RemainingAmountBase > 0m)
            .ToList();

        var positions = BuildPositions(
            startWeek,
            weeks,
            floorAmount,
            openingBalance,
            receivables.Select(r => (r.Id, r.SourceType, r.SourceId, r.ExpectedDate, r.AmountBase, r.ProbabilityPct, r.Confidence)).ToList(),
            payables,
            out var conservativeMinBalance,
            out var conservativeFirstShortfallWeek,
            out var conservativeDeficitAmount);

        return new ConsolidatedForecastView(
            ProjectIds: projectIds,
            StartWeek: startWeek,
            Weeks: weeks,
            Positions: positions,
            LowestBalance: positions.Count > 0 ? positions.Min(p => p.ClosingBalance) : openingBalance,
            DeficitWeeks: positions.Count(p => p.IsShortfall),
            OpeningBalance: openingBalance,
            OpeningBalanceSource: source,
            Warnings: warnings,
            ConservativeMinBalance: conservativeMinBalance,
            ConservativeFirstShortfallWeek: conservativeFirstShortfallWeek,
            ConservativeDeficitAmount: conservativeDeficitAmount);
    }

    // ── Internals ─────────────────────────────────────────────────────────────

    private async Task<ForecastInputs> LoadInputsAsync(
        Guid tenantId, Guid projectId,
        DateOnly startWeek, int weeks,
        CancellationToken ct)
    {
        var endDate = startWeek.AddDays(weeks * 7);

        var setting = await db.ForecastSettings
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.ProjectId == projectId)
            .Select(s => new { s.OpeningBalanceAmount })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        var receivables = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                     && r.ProjectId == projectId
                     && !r.Received
                     && r.ExpectedDate >= startWeek
                     && r.ExpectedDate < endDate)
            .Select(r => new ReceivableInput(
                r.Id, r.SourceType, r.SourceId, r.ExpectedDate, r.AmountBase, r.ProbabilityPct, r.Confidence))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var payablesRaw = await db.Payables
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId
                     && p.ProjectId == projectId
                     && !p.Paid
                     && p.Status != PayableStatuses.Disputed
                     && p.Status != PayableStatuses.Cancelled
                     && p.DueDate >= startWeek
                     && p.DueDate < endDate)
            .Select(p => new { p.Id, p.DueDate, p.AmountBase, p.PaidAmountBase })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var payables = payablesRaw
            .Select(p => new PayableInput(
                p.Id,
                p.DueDate,
                Math.Max(0m, p.AmountBase - (p.PaidAmountBase ?? 0m))))
            .Where(p => p.Amount > 0m)
            .ToList();

        return new ForecastInputs(
            setting?.OpeningBalanceAmount,
            receivables,
            payables);
    }

    private static string ComputeInputFingerprint(
        DateOnly startWeek,
        int weeks,
        decimal floorAmount,
        ForecastInputs inputs)
    {
        var canonical = new StringBuilder();
        canonical.Append("csh202:v1|")
            .Append(startWeek.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('|')
            .Append(weeks.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(floorAmount.ToString("0.####", CultureInfo.InvariantCulture)).Append('|')
            .Append(inputs.OpeningBalanceAmount.HasValue
                ? "open:" + inputs.OpeningBalanceAmount.Value.ToString("0.####", CultureInfo.InvariantCulture)
                : "open:missing")
            .Append('|');

        foreach (var r in inputs.Receivables
            .OrderBy(r => r.Id)
            .ThenBy(r => r.Date)
            .ThenBy(r => r.SourceType, StringComparer.Ordinal)
            .ThenBy(r => r.SourceId)
            .ThenBy(r => r.Amount)
            .ThenBy(r => r.ProbabilityPct)
            .ThenBy(r => r.Confidence, StringComparer.Ordinal))
        {
            canonical.Append("R|")
                .Append(r.Id.ToString("N")).Append('|')
                .Append(r.SourceType).Append('|')
                .Append(r.SourceId.ToString("N")).Append('|')
                .Append(r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('|')
                .Append(r.Amount.ToString("0.####", CultureInfo.InvariantCulture)).Append('|')
                .Append(r.ProbabilityPct.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(r.Confidence).Append('\n');
        }

        foreach (var p in inputs.Payables
            .OrderBy(p => p.Id)
            .ThenBy(p => p.Date)
            .ThenBy(p => p.Amount))
        {
            canonical.Append("P|")
                .Append(p.Id.ToString("N")).Append('|')
                .Append(p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('|')
                .Append(p.Amount.ToString("0.####", CultureInfo.InvariantCulture)).Append('\n');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static CashForecastView BuildView(
        Guid projectId,
        DateOnly startWeek,
        int weeks,
        decimal floorAmount,
        ForecastInputs inputs,
        DateTimeOffset generatedAt,
        ForecastSnapshot? snapshot)
    {
        var openingBalance = inputs.OpeningBalanceAmount ?? 0m;
        var warnings = new List<string>();
        var source = OpeningBalanceSourceSettings;
        if (!inputs.OpeningBalanceAmount.HasValue)
        {
            source = OpeningBalanceSourceMissing;
            warnings.Add(OpeningBalanceMissingWarning);
        }

        var positions = BuildPositions(
            startWeek,
            weeks,
            floorAmount,
            openingBalance,
            inputs.Receivables
                .Select(r => (r.Id, r.SourceType, r.SourceId, r.Date, r.Amount, r.ProbabilityPct, r.Confidence))
                .ToList(),
            inputs.Payables.Select(p => (p.Date, p.Amount)).ToList(),
            out var conservativeMinBalance,
            out var conservativeFirstShortfallWeek,
            out var conservativeDeficitAmount);

        return new CashForecastView(
            ProjectId: projectId,
            StartWeek: startWeek,
            Weeks: weeks,
            Positions: positions,
            LowestBalance: positions.Count > 0 ? positions.Min(p => p.ClosingBalance) : openingBalance,
            DeficitWeeks: positions.Count(p => p.IsShortfall),
            GeneratedAt: DateOnly.FromDateTime(generatedAt.UtcDateTime),
            OpeningBalance: openingBalance,
            OpeningBalanceSource: source,
            Warnings: warnings,
            ConservativeMinBalance: conservativeMinBalance,
            ConservativeFirstShortfallWeek: conservativeFirstShortfallWeek,
            ConservativeDeficitAmount: conservativeDeficitAmount,
            LastRefreshedAt: snapshot?.LastRefreshedAt,
            InputVersion: snapshot?.InputVersion,
            InputFingerprint: snapshot?.InputFingerprint,
            ConsumedDirtyVersion: snapshot?.ConsumedDirtyVersion);
    }

    private void PublishForecastEvents(
        Guid tenantId, Guid projectId,
        DateOnly startWeek, decimal floorAmount,
        CashForecastView view)
    {
        // Cash cannot use the host IOutbox: that writer is bound to PlatformDbContext and its rows
        // would not join the Cash transaction. Write through the Cash context instead.
        var outbox = new EfOutboxWriter(db, tenantContext, clock);

        outbox.Publish(
            new ForecastRefreshedV1(
                ProjectId: projectId,
                StartWeek: startWeek,
                Weeks: view.Weeks,
                LowestBalance: view.LowestBalance,
                DeficitWeeks: view.DeficitWeeks,
                GeneratedAt: view.GeneratedAt),
            projectId: projectId);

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
        decimal openingBalance,
        List<(Guid Id, string SourceType, Guid SourceId, DateOnly Date, decimal Amount, int ProbabilityPct, string Confidence)> receivables,
        List<(DateOnly Date, decimal Amount)> payables,
        out decimal conservativeMinBalance,
        out DateOnly? conservativeFirstShortfallWeek,
        out decimal? conservativeDeficitAmount)
    {
        var positions = new List<WeeklyCashPosition>(weeks);
        var runningBalance = openingBalance;
        var conservativeRunningBalance = openingBalance;

        for (int w = 0; w < weeks; w++)
        {
            var weekStart = startWeek.AddDays(w * 7);
            var weekEnd = weekStart.AddDays(6);

            var weekInflows = receivables
                .Where(r => r.Date >= weekStart && r.Date <= weekEnd)
                .Select(r => new ForecastInflowSource(
                    r.Id, r.SourceType, r.SourceId, r.Confidence, r.ProbabilityPct,
                    r.Amount, r.Amount * r.ProbabilityPct / 100m))
                .ToList();
            var inflows = weekInflows.Sum(r => r.ExpectedInflow);

            var outflows = payables
                .Where(p => p.Date >= weekStart && p.Date <= weekEnd)
                .Sum(p => p.Amount);

            var closing = runningBalance + inflows - outflows;
            var isShortfall = closing < floorAmount;

            // BR-CSH-05 conservative view: medium/low confidence inflows slip by 14 days;
            // high-confidence (certified/contractual) inflows stay in their expected week.
            var conservativeInflows = receivables
                .Where(r => ConservativeDate(r.Date, r.Confidence) >= weekStart
                         && ConservativeDate(r.Date, r.Confidence) <= weekEnd)
                .Sum(r => r.Amount * r.ProbabilityPct / 100m);

            var conservativeClosing = conservativeRunningBalance + conservativeInflows - outflows;
            var isConservativeShortfall = conservativeClosing < floorAmount;

            var nearTermInflows = receivables
                .Where(r => r.Date > weekEnd && r.Date <= weekEnd.AddDays(14) && r.ProbabilityPct >= 70)
                .Sum(r => r.Amount * r.ProbabilityPct / 100m);

            var deficitReasons = new List<string>();
            if (isShortfall)
            {
                if (outflows > 0 && runningBalance + inflows < outflows + floorAmount)
                    deficitReasons.Add("outflows_exceed_available_cash");
                if (floorAmount > 0)
                    deficitReasons.Add("closing_below_floor");
            }
            if (isConservativeShortfall)
            {
                if (receivables.Any(r => r.Date >= weekStart && r.Date <= weekEnd
                        && !string.Equals(r.Confidence, "high", StringComparison.OrdinalIgnoreCase)))
                    deficitReasons.Add("medium_low_confidence_inflows_deferred");
                if (!deficitReasons.Contains("outflows_exceed_available_cash")) 
                    deficitReasons.Add("conservative_outflows_exceed_available_cash");
            }

            // Existing heuristic pending owner approval (Spec 10 does not define this formula).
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
                IsShortfall: isShortfall,
                ConservativeClosingBalance: conservativeClosing,
                IsConservativeShortfall: isConservativeShortfall,
                InflowSources: weekInflows,
                DeficitReasons: deficitReasons));

            runningBalance = closing;
            conservativeRunningBalance = conservativeClosing;
        }

        conservativeMinBalance = positions.Count > 0
            ? positions.Min(p => p.ConservativeClosingBalance)
            : openingBalance;
        var firstConservativeShortfall = positions.FirstOrDefault(p => p.IsConservativeShortfall);
        conservativeFirstShortfallWeek = firstConservativeShortfall?.WeekStarting;
        conservativeDeficitAmount = firstConservativeShortfall is null
            ? null
            : floorAmount - firstConservativeShortfall.ConservativeClosingBalance;

        return positions;
    }

    private static DateOnly ConservativeDate(DateOnly expectedDate, string confidence) =>
        string.Equals(confidence, "high", StringComparison.OrdinalIgnoreCase)
            ? expectedDate
            : expectedDate.AddDays(ConservativeDelayDays);

    private sealed record ReceivableInput(
        Guid Id,
        string SourceType,
        Guid SourceId,
        DateOnly Date,
        decimal Amount,
        int ProbabilityPct,
        string Confidence);

    private sealed record PayableInput(Guid Id, DateOnly Date, decimal Amount);

    private sealed record ForecastInputs(
        decimal? OpeningBalanceAmount,
        List<ReceivableInput> Receivables,
        List<PayableInput> Payables);
}
