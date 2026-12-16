using System.Text.Json;
using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Contracts.Events;
using Construction.Planning.Core.Application.Baselines;
using Construction.Planning.Core.Domain.Baselines;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Construction.Planning.Infrastructure.Baselines;

internal sealed class BaselineService(
    PlanningDbContext db,
    ITenantContext tenant,
    IProjectContext projects,
    IProjectDirectory projectDirectory,
    IWorkPackageDirectory workPackages,
    ICoreCalendar calendars,
    IApprovedBudgetWeights budgets,
    IPlanningNumberGateway numbers,
    IPlannedProgressQuery plannedProgress,
    IClock clock) : IBaselineService
{
    private const int FormulaVersion = 1;
    private const int MaxInlinePayloadBytes = 200 * 1024;

    public async Task<Result<IReadOnlyList<BaselineDto>>> ListAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await AccessAsync(projectId, false, PlanningPermissions.BaselineView, ct).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<IReadOnlyList<BaselineDto>>(access.Error);

        var rows = await db.Baselines.AsNoTracking().Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.Version).ThenByDescending(x => x.CreatedAt).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<BaselineDto>>([.. rows.Select(x => ToDto(x, false))]);
    }

    public async Task<Result<BaselineDto>> GetAsync(Guid baselineId, bool includeActivities, CancellationToken ct = default)
    {
        var baseline = await LoadAsync(baselineId, ct).ConfigureAwait(false);
        if (baseline is null)
            return Result.Failure<BaselineDto>(NotFound());

        var access = await AccessAsync(baseline.ProjectId, false, PlanningPermissions.BaselineView, ct).ConfigureAwait(false);
        return access.IsFailure
            ? Result.Failure<BaselineDto>(access.Error)
            : Result.Success(ToDto(baseline, includeActivities));
    }

    public async Task<Result<PlannedProgressDto>> GetPlannedProgressAsync(
        Guid projectId, DateOnly asOf, Guid? workPackageId, CancellationToken ct = default)
    {
        var access = await AccessAsync(projectId, false, PlanningPermissions.BaselineView, ct).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<PlannedProgressDto>(access.Error);

        var pct = await plannedProgress.GetPlannedPercentAsync(projectId, asOf, workPackageId, ct).ConfigureAwait(false);
        return Result.Success(new PlannedProgressDto(projectId, workPackageId, asOf, pct));
    }

    public async Task<Result<BaselineDto>> CreateAsync(Guid projectId, CreateBaselineRequest request, CancellationToken ct = default)
    {
        var access = await AccessAsync(projectId, true, PlanningPermissions.BaselineCreate, ct).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<BaselineDto>(access.Error);

        var schedule = await LoadScheduleAsync(projectId, ct).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<BaselineDto>(Failure(PlanningErrorCodes.ScheduleNotFound, ErrorType.NotFound));
        if (schedule.IsDirty)
            return Result.Failure<BaselineDto>(Failure("planning.schedule_dirty"));
        if (await db.Baselines.AnyAsync(x => x.ProjectId == projectId && x.Status == BaselineStatus.Draft, ct).ConfigureAwait(false))
            return Result.Failure<BaselineDto>(Failure("planning.baseline_draft_exists", ErrorType.Conflict));

        var current = await db.Baselines.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IsCurrent, ct).ConfigureAwait(false);

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.CreateVersion7();
            var number = await numbers.AllocateAsync(db.Database.GetDbConnection(), tx.GetDbTransaction(), "PLN_BL", id, ct).ConfigureAwait(false);
            var baseline = ScheduleBaseline.CreateDraft(
                id, tenant.Current, schedule.Id, projectId, number, request.Name,
                (current?.Version ?? 0) + 1, current?.Id, request.ChangeReason, request.ReasonCategory);
            baseline.ReplaceActivities(await CopyAsync(baseline, schedule, ct).ConfigureAwait(false));
            db.Baselines.Add(baseline);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(baseline, false));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<BaselineDto>(Failure(violation.Code));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure<BaselineDto>(Failure("planning.baseline_draft_exists", ErrorType.Conflict));
        }
    }

    public Task<Result<BaselineDto>> RefreshAsync(Guid baselineId, uint? expectedRowVersion, CancellationToken ct = default) =>
        ChangeDraftAsync(baselineId, expectedRowVersion, PlanningPermissions.BaselineCreate, async baseline =>
        {
            var schedule = await LoadScheduleAsync(baseline.ProjectId, ct).ConfigureAwait(false);
            if (schedule is null || schedule.IsDirty)
                throw new DomainRuleViolation("planning.schedule_dirty");

            var copy = await CopyAsync(baseline, schedule, ct).ConfigureAwait(false);
            db.BaselineActivities.RemoveRange(baseline.Activities);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            baseline.ReplaceActivities(copy);
            db.BaselineActivities.AddRange(copy);
            // The header must change too, so the version the approver holds goes stale.
            db.Entry(baseline).Property(x => x.UpdatedAt).IsModified = true;
        }, ct);

    public Task<Result<BaselineDto>> CancelAsync(Guid baselineId, uint? expectedRowVersion, CancellationToken ct = default) =>
        ChangeDraftAsync(baselineId, expectedRowVersion, PlanningPermissions.BaselineCreate, baseline =>
        {
            baseline.Cancel();
            return Task.CompletedTask;
        }, ct);

    public Task<Result<BaselineDto>> ApproveAsync(
        Guid actor, Guid baselineId, uint? expectedRowVersion, ApproveBaselineRequest request, CancellationToken ct = default) =>
        ChangeDraftAsync(baselineId, expectedRowVersion, PlanningPermissions.BaselineApprove, async baseline =>
        {
            var schedule = await LoadScheduleAsync(baseline.ProjectId, ct).ConfigureAwait(false);
            await EnsurePrerequisitesAsync(baseline, schedule, ct).ConfigureAwait(false);

            var projectCalendar = await calendars.GetAsync(baseline.ProjectId, ct).ConfigureAwait(false);
            var calendar = new WorkingCalendar(projectCalendar.Weekend, projectCalendar.Holidays);
            var planned = baseline.Activities.Where(x => x.ActivityType != "summary")
                .Select(PlannedProgressQuery.ToPlanned).ToArray();
            var budgetWeights = await budgets.GetAsync(baseline.ProjectId, ct).ConfigureAwait(false);
            var curve = PlannedProgressCalculator.Curve(planned, budgetWeights, calendar);

            var previous = await db.Baselines
                .SingleOrDefaultAsync(x => x.ProjectId == baseline.ProjectId && x.IsCurrent, ct).ConfigureAwait(false);
            DateOnly? previousFinish = null;
            if (previous is not null)
            {
                previousFinish = await db.BaselineActivities.Where(x => x.BaselineId == previous.Id)
                    .MaxAsync(x => x.PlannedFinish, ct).ConfigureAwait(false);
                previous.Supersede();
                // Saved first: only one baseline of a project may be current at any moment.
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            var points = curve.Points.Select(point => new BaselineCurvePoint
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenant.Current,
                BaselineId = baseline.Id,
                ProjectId = baseline.ProjectId,
                WorkPackageId = point.WorkPackageId,
                PointDate = point.Date,
                PlannedPct = point.Pct
            }).ToArray();
            baseline.Approve(actor, clock.UtcNow.UtcDateTime, request.ChangeReason, curve.WeightBasis, points);
            db.BaselineCurvePoints.AddRange(points);
            schedule!.SetCurrentBaseline(baseline.Id);
            Publish(actor, baseline, previous, previousFinish, planned, budgetWeights, curve);
        }, ct);

    private async Task<Result<BaselineDto>> ChangeDraftAsync(
        Guid baselineId, uint? expectedRowVersion, string permission,
        Func<ScheduleBaseline, Task> change, CancellationToken ct)
    {
        var baseline = await LoadAsync(baselineId, ct).ConfigureAwait(false);
        if (baseline is null)
            return Result.Failure<BaselineDto>(NotFound());

        var access = await AccessAsync(baseline.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<BaselineDto>(access.Error);
        if (expectedRowVersion is not null && baseline.RowVersion != expectedRowVersion)
            return Result.Failure<BaselineDto>(Stale());

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            baseline.EnsureDraft();
            await change(baseline).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToDto(baseline, false));
        }
        catch (DomainRuleViolation violation)
        {
            var type = violation.Code == "planning.baseline_not_draft" ? ErrorType.Conflict : ErrorType.Validation;
            return Result.Failure<BaselineDto>(Failure(violation.Code, type));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<BaselineDto>(Stale());
        }
    }

    /// <summary>BR-PLN-13. A dependency cycle cannot pass: a schedule with one never stops being dirty.</summary>
    private async Task EnsurePrerequisitesAsync(ScheduleBaseline baseline, Schedule? schedule, CancellationToken ct)
    {
        if (schedule is null || schedule.IsDirty)
            throw new DomainRuleViolation("planning.schedule_dirty");

        var project = await projectDirectory.ValidateActiveAsync(baseline.ProjectId, ct).ConfigureAwait(false);
        var tasks = baseline.Activities.Where(x => x.ActivityType != "summary").ToArray();
        if (project.IsFailure || tasks.Length == 0 || tasks.Any(x =>
                x.WorkPackageId is null || x.PlannedStart is null || x.PlannedFinish is null))
            throw new DomainRuleViolation("planning.baseline_prereq_failed");
    }

    private async Task<BaselineActivity[]> CopyAsync(ScheduleBaseline baseline, Schedule schedule, CancellationToken ct)
    {
        var copy = schedule.Activities.Where(x => !x.IsDeleted).Select(x => new BaselineActivity
        {
            Id = Guid.CreateVersion7(),
            TenantId = baseline.TenantId,
            BaselineId = baseline.Id,
            ActivityId = x.Id,
            ActivityCode = x.ActivityCode,
            WbsCode = x.WbsCode,
            NameAr = x.NameAr,
            NameEn = x.NameEn,
            ActivityType = x.Type == ActivityType.Task ? "task" : x.Type == ActivityType.Milestone ? "milestone" : "summary",
            WorkPackageId = x.WorkPackageId,
            ZoneId = x.ZoneId,
            PlannedStart = x.PlannedStart ?? x.EarlyStart,
            PlannedFinish = x.PlannedFinish ?? x.EarlyFinish,
            DurationDays = x.DurationDays,
            PlannedQuantity = x.PlannedQuantity,
            UnitCode = x.UnitCode,
            TotalFloatDays = x.TotalFloatDays,
            IsCritical = x.IsCritical
        }).ToArray();

        foreach (var group in copy.Where(x => x.WorkPackageId is not null && x.ActivityType != "summary")
                     .GroupBy(x => x.WorkPackageId!.Value))
        {
            var workPackage = await workPackages.FindAsync(baseline.ProjectId, group.Key, ct).ConfigureAwait(false);
            var rows = group.ToArray();
            var weights = PlannedProgressCalculator.Weights(
                workPackage?.ProgressMethod ?? string.Empty,
                [.. rows.Select(x => (x.PlannedQuantity, x.UnitCode, x.DurationDays))]);
            for (var i = 0; i < rows.Length; i++)
                rows[i].Weight = weights[i];
        }

        return copy;
    }

    private void Publish(
        Guid actor, ScheduleBaseline baseline, ScheduleBaseline? previous, DateOnly? previousFinish,
        PlannedActivity[] planned, IReadOnlyDictionary<Guid, decimal>? budgetWeights, PlannedCurve curve)
    {
        var useBudget = curve.WeightBasis == "budget";
        var packages = planned.GroupBy(x => x.WorkPackageId).Select(group => new BaselineWorkPackageV1(
            group.Key, group.Min(x => x.Start), group.Max(x => x.Finish),
            useBudget ? budgetWeights![group.Key] : 1m,
            [.. curve.Points.Where(p => p.WorkPackageId == group.Key).Select(p => new BaselinePointV1(p.Date, p.Pct))]))
            .ToArray();
        BaselinePointV1[] projectPoints =
            [.. curve.Points.Where(p => p.WorkPackageId is null).Select(p => new BaselinePointV1(p.Date, p.Pct))];
        var start = planned.Min(x => x.Start);
        var finish = planned.Max(x => x.Finish);

        var inline = JsonSerializer.SerializeToUtf8Bytes(new { packages, projectPoints }).Length <= MaxInlinePayloadBytes;
        if (!inline)
        {
            packages = [.. packages.Select(x => x with { Points = [] })];
            projectPoints = [];
        }

        var outbox = new EfOutboxWriter(db, tenant, clock);
        if (previous is null)
        {
            outbox.Publish(new ScheduleBaselinedV1(
                baseline.ScheduleId, baseline.Id, baseline.BaselineNo, baseline.Version, start, finish,
                FormulaVersion, inline, packages, projectPoints), baseline.ProjectId, actor);
            return;
        }

        outbox.Publish(new ScheduleRevisedV1(
            baseline.ScheduleId, baseline.Id, baseline.BaselineNo, baseline.Version, start, finish,
            FormulaVersion, inline, packages, projectPoints, previous.Id, baseline.ChangeReason!,
            baseline.ReasonCategory, previousFinish is DateOnly old ? finish.DayNumber - old.DayNumber : 0),
            baseline.ProjectId, actor);
    }

    private Task<ScheduleBaseline?> LoadAsync(Guid id, CancellationToken ct) =>
        db.Baselines.Include(x => x.Activities).SingleOrDefaultAsync(x => x.Id == id, ct);

    private Task<Schedule?> LoadScheduleAsync(Guid projectId, CancellationToken ct) =>
        db.Schedules.Include(x => x.Activities).SingleOrDefaultAsync(x => x.ProjectId == projectId, ct);

    private Task<Result> AccessAsync(Guid projectId, bool isWrite, string permission, CancellationToken ct) =>
        projects.EnsureAccessAsync(projectId, isWrite, permission, ct);

    private static BaselineDto ToDto(ScheduleBaseline x, bool includeActivities) => new(
        x.Id, x.ProjectId, x.ScheduleId, x.BaselineNo, x.Name, x.Version, x.Status, x.IsCurrent, x.ChangeReason,
        x.ReasonCategory, x.WeightBasis, x.ApprovedAt, unchecked((int)x.RowVersion),
        includeActivities
            ? [.. x.Activities.OrderBy(a => a.ActivityCode, StringComparer.Ordinal).Select(a => new BaselineActivityDto(
                a.ActivityId, a.ActivityCode, a.WorkPackageId, a.ActivityType, a.PlannedStart, a.PlannedFinish,
                a.DurationDays, a.Weight))]
            : null);

    private static Error Failure(string code, ErrorType type = ErrorType.Validation)
    {
        var message = PlanningErrorCodes.English(code);
        return type switch
        {
            ErrorType.Conflict => Error.Conflict(code, message),
            ErrorType.NotFound => Error.NotFound(code, message),
            _ => Error.Validation(code, message)
        };
    }

    private static Error NotFound() => Failure("planning.baseline_not_found", ErrorType.NotFound);

    private static Error Stale() => Error.PreconditionFailed(
        "concurrency.precondition_failed", "The resource changed since it was read.");
}
