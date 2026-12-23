using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Tasks;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Core.Domain;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure;

internal sealed class ExceptionEngine(
    ReportingDbContext db,
    ITenantContext tenant,
    ICostPositionQuery costs,
    IPendingApprovalQuery pendingApprovals,
    ProjectionBackfill backfill,
    ExceptionRuleLoader ruleLoader,
    IClock clock,
    ISystemTaskGateway? systemTasks = null) : IExceptionEngine
{
    public async Task EvaluateProjectAsync(Guid projectId, DateOnly asOf, CancellationToken ct = default)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ProjectId == projectId, ct)
            .ConfigureAwait(false);
        if (project?.BackfilledAt is null)
        {
            await backfill.RunAsync(projectId, ct).ConfigureAwait(false);
        }

        var effectiveRules = await ruleLoader.LoadForProjectAsync(projectId, ct).ConfigureAwait(false);
        var position = await costs.GetAsync(projectId, asOf, ct).ConfigureAwait(false);
        var money = position.WorkPackages.ToDictionary(x => x.WorkPackageId);
        var trades = await db.Trades.AsNoTracking()
            .Where(x => x.ProjectId == projectId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var known = trades.ToDictionary(x => x.WorkPackageId);

        var tradeFacts = new List<TradeExceptionFact>();
        foreach (var id in known.Keys.Union(money.Keys))
        {
            var trade = known.GetValueOrDefault(id);
            var cost = money.GetValueOrDefault(id);
            if (trade is { IsArchived: true } && cost is null)
            {
                continue;
            }

            tradeFacts.Add(new TradeExceptionFact(
                id,
                cost?.Budget,
                cost?.Accrued,
                trade?.ActualPct,
                cost?.Cpi,
                cost?.Spi,
                cost?.Eac));
        }

        var now = clock.UtcNow;
        var referenceTime = ReferenceTime(now, asOf);
        var allApprovals = await pendingApprovals.ListAsync(ct).ConfigureAwait(false);
        var approvalFacts = allApprovals
            .Where(x => x.ProjectId == projectId)
            .Select(x => new ApprovalExceptionFact(
                x.InstanceId,
                x.Amount,
                (decimal)Math.Max(0d, (referenceTime - x.RequestedAt).TotalDays)))
            .ToList();

        var candidates = ExceptionRules.Evaluate(tradeFacts, approvalFacts, effectiveRules);
        var candidateByKey = candidates.ToDictionary(x => x.Key, StringComparer.Ordinal);

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var active = await db.Exceptions
            .Where(x => x.ProjectId == projectId && x.State != ExceptionStates.Resolved)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var activeByKey = active.ToDictionary(x => x.ExceptionKey, StringComparer.Ordinal);
        var resolvedIds = new List<Guid>();

        foreach (var candidate in candidates)
        {
            if (activeByKey.TryGetValue(candidate.Key, out var existing))
            {
                existing.Observe(candidate.Severity, candidate.MeasureAmount, now, asOf);
            }
            else
            {
                db.Exceptions.Add(ReportingException.CreateOpen(tenant.Current, projectId, candidate, now));
            }
        }

        foreach (var existing in active)
        {
            if (candidateByKey.ContainsKey(existing.ExceptionKey))
            {
                continue;
            }

            var reason = effectiveRules.TryGetValue(existing.RuleCode, out var rule) && !rule.IsEnabled
                ? "rule_disabled"
                : "condition_cleared";
            existing.Resolve(now, reason);
            resolvedIds.Add(existing.Id);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);

        if (systemTasks is not null)
        {
            foreach (var resolvedId in resolvedIds)
            {
                await systemTasks.ResolveSystemTaskAsync(
                    tenant.Current.Value,
                    $"reporting.exception.open:{resolvedId}",
                    "Reporting exception resolved.",
                    cancellationToken: ct).ConfigureAwait(false);
            }

            var open = await db.Exceptions.AsNoTracking()
                .Where(x => x.ProjectId == projectId && x.State == ExceptionStates.Open)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            foreach (var item in open)
            {
                await systemTasks.EnsureSystemTaskAsync(new SystemTaskRequest(
                    tenant.Current.Value,
                    projectId,
                    $"reporting.exception.open:{item.Id}",
                    "review",
                    $"Review reporting exception {item.RuleCode}",
                    "reporting.exception",
                    item.Id,
                    ["project_manager", "cost_qs_engineer"],
                    Guid.Empty,
                    SourceNumber: item.RuleCode,
                    SourceTitle: item.RuleCode,
                    Priority: item.Severity == ExceptionSeverities.Critical ? "high" : "normal"), ct)
                    .ConfigureAwait(false);
            }
        }
    }

    private static DateTimeOffset ReferenceTime(DateTimeOffset now, DateOnly asOf)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        return asOf > today
            ? new DateTimeOffset(asOf.ToDateTime(TimeOnly.FromDateTime(now.UtcDateTime)), TimeSpan.Zero)
            : now;
    }
}
