using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Planning.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Core.Domain;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure;

/// <summary>
/// Names and progress come from the read models. Money and planned percent are asked from their owners
/// at read time: Cost publishes no "entry posted" event that a projection could follow.
/// </summary>
internal sealed class DashboardQuery(
    ReportingDbContext db,
    IProjectContext projects,
    ICostPositionQuery costs,
    IPlannedProgressQuery planned,
    ProjectionBackfill backfill,
    IClock clock) : IDashboardQuery
{
    public async Task<Result<ProjectDashboardDto>> GetDashboardAsync(Guid projectId, bool includeCost, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(projectId, ReportingPermissions.DashboardView, ct).ConfigureAwait(false);
        if (loaded.IsFailure)
            return Result.Failure<ProjectDashboardDto>(loaded.Error);

        var (project, position, rows, asOf) = loaded.Value;
        var plannedPct = await planned.GetPlannedPercentAsync(projectId, asOf, null, ct).ConfigureAwait(false);
        var trades = position.WorkPackages;

        var cost = includeCost
            ? new ProjectCostDto(
                project.Currency ?? string.Empty,
                Sum(trades, x => x.Budget), Sum(trades, x => x.Committed), Sum(trades, x => x.Accrued),
                Sum(trades, x => x.Invoiced), Sum(trades, x => x.Paid), position.Cpi, position.Spi)
            : null;

        return Result.Success(new ProjectDashboardDto(
            projectId, project.Code ?? string.Empty, project.NameAr ?? string.Empty, project.Status ?? string.Empty, asOf,
            plannedPct / 100m, project.ActualPct,
            rows.Count(x => x.Status == "late"), rows.Count(x => x.Status == "at_risk"), cost));
    }

    public async Task<Result<IReadOnlyList<TradeScorecardRowDto>>> GetScorecardAsync(
        Guid projectId, bool includeCost, CancellationToken ct = default)
    {
        var loaded = await LoadAsync(projectId, ReportingPermissions.ScorecardView, ct).ConfigureAwait(false);
        if (loaded.IsFailure)
            return Result.Failure<IReadOnlyList<TradeScorecardRowDto>>(loaded.Error);

        IReadOnlyList<TradeScorecardRowDto> rows = includeCost
            ? loaded.Value.Rows
            : [.. loaded.Value.Rows.Select(x => x with { Cost = null })];
        return Result.Success(rows);
    }

    /// <summary>Rows always carry cost here; the status needs it even when the caller may not see it.</summary>
    private async Task<Result<(ProjectRow Project, ProjectCostPosition Position, List<TradeScorecardRowDto> Rows, DateOnly AsOf)>> LoadAsync(
        Guid projectId, string permission, CancellationToken ct)
    {
        var access = await projects.EnsureAccessAsync(projectId, false, permission, ct).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<(ProjectRow, ProjectCostPosition, List<TradeScorecardRowDto>, DateOnly)>(access.Error);

        var project = await FindAsync(projectId, ct).ConfigureAwait(false);
        if (project?.BackfilledAt is null)
        {
            await backfill.RunAsync(projectId, ct).ConfigureAwait(false);
            project = await FindAsync(projectId, ct).ConfigureAwait(false);
        }

        if (project is null)
            return Result.Failure<(ProjectRow, ProjectCostPosition, List<TradeScorecardRowDto>, DateOnly)>(
                Error.NotFound("reporting.project_not_projected", "No report data exists for this project yet."));

        var asOf = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var position = await costs.GetAsync(projectId, asOf, ct).ConfigureAwait(false);
        var money = position.WorkPackages.ToDictionary(x => x.WorkPackageId);
        var trades = await db.Trades.AsNoTracking().Where(x => x.ProjectId == projectId).ToListAsync(ct).ConfigureAwait(false);

        var rows = new List<TradeScorecardRowDto>();
        var known = trades.ToDictionary(x => x.WorkPackageId);
        foreach (var id in known.Keys.Union(money.Keys))
        {
            var trade = known.GetValueOrDefault(id);
            var cost = money.GetValueOrDefault(id);
            // An archived work package stays only while money is recorded against it.
            if (trade is { IsArchived: true } && cost is null)
                continue;

            var (status, reasons) = TradeStatusClassifier.Classify(cost?.Budget, trade?.ActualPct, cost?.Cpi, cost?.Spi);
            var plannedPct = await planned.GetPlannedPercentAsync(projectId, asOf, id, ct).ConfigureAwait(false);
            rows.Add(new TradeScorecardRowDto(
                id, trade?.Code, trade?.NameAr, status, reasons, plannedPct / 100m, trade?.ActualPct,
                new TradeCostDto(cost?.Budget, cost?.Committed, cost?.Accrued, cost?.Invoiced, cost?.Paid,
                    cost?.Pv, cost?.Ev, cost?.Cpi, cost?.Spi)));
        }

        rows.Sort((a, b) => string.CompareOrdinal(a.Code, b.Code));
        return Result.Success((project, position, rows, asOf));
    }

    private Task<ProjectRow?> FindAsync(Guid projectId, CancellationToken ct) =>
        db.Projects.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId, ct);

    private static decimal? Sum(IEnumerable<WorkPackageCostPosition> rows, Func<WorkPackageCostPosition, decimal?> pick)
    {
        var values = rows.Select(pick).Where(x => x is not null).ToArray();
        return values.Length == 0 ? null : values.Sum(x => x!.Value);
    }
}
