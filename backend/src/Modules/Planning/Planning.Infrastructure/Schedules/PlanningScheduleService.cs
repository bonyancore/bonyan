using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Schedules;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Construction.Planning.Infrastructure.Schedules;

internal sealed class PlanningScheduleService(
    PlanningDbContext db,
    ITenantContext tenantContext,
    IProjectContext projectContext,
    IPlanningCoreReferenceValidator references,
    ICoreCalendar calendars) : IScheduleService
{
    public async Task<Result<ScheduleDto>> GetForProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var access = await EnsureProjectAccessAsync(projectId, PlanningPermissions.ScheduleView, isWrite: false, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);

        var schedule = await LoadByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        return schedule is null
            ? Result.Failure<ScheduleDto>(NotFound())
            : Result.Success(ScheduleMapper.ToDto(schedule));
    }

    public async Task<Result<ScheduleDto>> GetAsync(Guid scheduleId, CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ScheduleDto>(NotFound());

        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ScheduleView, isWrite: false, cancellationToken).ConfigureAwait(false);
        return access.IsFailure
            ? Result.Failure<ScheduleDto>(access.Error)
            : Result.Success(ScheduleMapper.ToDto(schedule));
    }

    public async Task<Result<ScheduleDto>> CreateAsync(
        Guid projectId,
        CreateScheduleRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await EnsureProjectAccessAsync(projectId, PlanningPermissions.ScheduleManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);

        try
        {
            var schedule = Schedule.Create(
                Guid.CreateVersion7(), tenantContext.Current, projectId,
                request.Name, request.StartDate, request.DataDate);
            db.Schedules.Add(schedule);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(schedule));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<ScheduleDto>(DomainError(violation.Code));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Result.Failure<ScheduleDto>(Error.Conflict(
                PlanningErrorCodes.ScheduleExists,
                PlanningErrorCodes.English(PlanningErrorCodes.ScheduleExists)));
        }
    }

    public async Task<Result<ScheduleDto>> UpdateAsync(
        Guid scheduleId,
        uint? expectedRowVersion,
        UpdateScheduleRequest request,
        CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ScheduleDto>(NotFound());

        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ScheduleManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure<ScheduleDto>(PreconditionFailed());

        try
        {
            schedule.Update(request.Name, request.StartDate, request.DataDate);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(schedule));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<ScheduleDto>(DomainError(violation.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        }
    }

    public async Task<Result<ScheduleDto>> FreezeAsync(Guid scheduleId, uint? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ScheduleDto>(NotFound());
        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ScheduleManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        try
        {
            schedule.Freeze();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(schedule));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        }
    }

    public async Task<Result<ScheduleDto>> UnfreezeAsync(Guid scheduleId, uint? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ScheduleDto>(NotFound());
        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ScheduleManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        try
        {
            schedule.Unfreeze();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(schedule));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        }
    }

    public async Task<Result<ScheduleDto>> CalculateAsync(
        Guid scheduleId,
        uint? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ScheduleDto>(NotFound());

        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ScheduleManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        if (schedule.Status == ScheduleStatus.Frozen)
            return Result.Failure<ScheduleDto>(DomainError("planning.schedule_frozen"));

        var projectCalendar = await calendars.GetAsync(schedule.ProjectId, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = ScheduleCalculator.Calculate(
                schedule.ProjectId,
                schedule.StartDate,
                [.. schedule.Activities.Where(x => !x.IsDeleted)
                    .Select(x => new ScheduleActivityInput(x.Id, x.Type, x.DurationDays, x.ParentActivityId))],
                [.. schedule.Dependencies
                    .Select(x => new ScheduleDependencyInput(x.PredecessorActivityId, x.SuccessorActivityId, x.Type, x.LagDays))],
                new WorkingCalendar(projectCalendar.Weekend, projectCalendar.Holidays));
            schedule.ApplyCalculation(result, Guid.CreateVersion7());
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(schedule));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<ScheduleDto>(DomainError(violation.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        }
    }

    public async Task<Result<ScheduleDto>> ImportAsync(Guid scheduleId, uint? expectedRowVersion,
        ImportScheduleRequest request, CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ScheduleDto>(NotFound());
        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ActivityManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ScheduleDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        if (schedule.Status == ScheduleStatus.Frozen)
            return Result.Failure<ScheduleDto>(DomainError("planning.schedule_frozen"));
        try
        {
            var rows = ScheduleCsvParser.Parse(request.Csv);
            var existing = schedule.Activities.Where(x => !x.IsDeleted)
                .ToDictionary(x => x.WbsCode, StringComparer.OrdinalIgnoreCase);
            var rowByWbs = new Dictionary<string, ScheduleCsvRow>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (existing.ContainsKey(row.WbsCode) || !rowByWbs.TryAdd(row.WbsCode, row))
                    return Result.Failure<ScheduleDto>(DomainError("planning.activity_duplicate"));
            }
            var orderedRows = OrderImportRows(rows, rowByWbs, existing);
            foreach (var row in orderedRows)
            {
                var referenceCheck = await references.ValidateActivityReferencesAsync(
                    schedule.ProjectId, row.WorkPackageId, row.ZoneId, cancellationToken).ConfigureAwait(false);
                if (referenceCheck.IsFailure)
                    return Result.Failure<ScheduleDto>(referenceCheck.Error);
            }
            var idByWbs = existing.ToDictionary(x => x.Key, x => x.Value.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var row in orderedRows)
                idByWbs[row.WbsCode] = Guid.CreateVersion7();
            foreach (var row in orderedRows)
            {
                Guid? parentId = row.ParentWbs is null ? null : idByWbs[row.ParentWbs];
                var activity = Activity.Create(idByWbs[row.WbsCode], schedule.TenantId, schedule.Id,
                    schedule.ProjectId, row.WbsCode, row.ActivityCode, null, row.Name,
                    ActivityTypeNames.Parse(row.Type), row.DurationDays, row.WorkPackageId, row.ZoneId,
                    parentId, row.PlannedQuantity, row.UnitCode, row.PlannedStart, row.PlannedFinish);
                schedule.AddActivity(activity);
            }
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(schedule));
        }
        catch (DomainRuleViolation violation)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<ScheduleDto>(DomainError(violation.Code));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            db.ChangeTracker.Clear();
            return Result.Failure<ScheduleDto>(Error.Conflict(
                PlanningErrorCodes.ActivityDuplicate,
                PlanningErrorCodes.English(PlanningErrorCodes.ActivityDuplicate)));
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<ScheduleDto>(PreconditionFailed());
        }
    }

    private static List<ScheduleCsvRow> OrderImportRows(IReadOnlyList<ScheduleCsvRow> rows,
        Dictionary<string, ScheduleCsvRow> rowByWbs, Dictionary<string, Activity> existing)
    {
        var ordered = new List<(ScheduleCsvRow Row, int Depth)>();
        foreach (var row in rows)
            ordered.Add((row, ImportDepth(row, rowByWbs, existing, [])));
        return ordered.OrderBy(x => x.Depth).Select(x => x.Row).ToList();
    }

    private static int ImportDepth(ScheduleCsvRow row, Dictionary<string, ScheduleCsvRow> rowByWbs,
        Dictionary<string, Activity> existing, HashSet<string> path)
    {
        if (row.ParentWbs is null) return 0;
        if (existing.ContainsKey(row.ParentWbs)) return 1;
        if (!rowByWbs.TryGetValue(row.ParentWbs, out var parent) || !path.Add(row.WbsCode))
            throw new DomainRuleViolation("planning.schedule_import_invalid");
        var depth = 1 + ImportDepth(parent, rowByWbs, existing, path);
        path.Remove(row.WbsCode);
        return depth;
    }

    public async Task<Result<ActivityDto>> CreateActivityAsync(
        Guid scheduleId,
        uint? expectedScheduleRowVersion,
        CreateActivityRequest request,
        CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ActivityDto>(NotFound());

        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ActivityManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ActivityDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedScheduleRowVersion))
            return Result.Failure<ActivityDto>(PreconditionFailed());

        try
        {
            var activity = Activity.Create(
                Guid.CreateVersion7(), schedule.TenantId, schedule.Id, schedule.ProjectId,
                request.WbsCode, request.ActivityCode, request.NameAr, request.NameEn,
                ActivityTypeNames.Parse(request.Type), request.DurationDays,
                request.WorkPackageId, request.ZoneId, request.ParentActivityId,
                request.PlannedQuantity, request.UnitCode, request.PlannedStart,
                request.PlannedFinish, request.ResponsibleUserId);

            var referenceCheck = await references.ValidateActivityReferencesAsync(
                schedule.ProjectId, request.WorkPackageId, request.ZoneId, cancellationToken).ConfigureAwait(false);
            if (referenceCheck.IsFailure)
                return Result.Failure<ActivityDto>(referenceCheck.Error);

            schedule.AddActivity(activity);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(activity));
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result.Failure<ActivityDto>(Error.Validation(
                PlanningErrorCodes.ActivityInvalid,
                PlanningErrorCodes.English(PlanningErrorCodes.ActivityInvalid)));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<ActivityDto>(DomainError(violation.Code));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Result.Failure<ActivityDto>(Error.Conflict(
                PlanningErrorCodes.ActivityDuplicate,
                PlanningErrorCodes.English(PlanningErrorCodes.ActivityDuplicate)));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ActivityDto>(PreconditionFailed());
        }
    }

    public async Task<Result<ActivityDto>> UpdateActivityAsync(
        Guid activityId,
        uint? expectedRowVersion,
        UpdateActivityRequest request,
        CancellationToken cancellationToken = default)
    {
        var activity = await db.Activities.SingleOrDefaultAsync(x => x.Id == activityId, cancellationToken).ConfigureAwait(false);
        if (activity is null)
            return Result.Failure<ActivityDto>(ActivityNotFound());

        var access = await EnsureProjectAccessAsync(activity.ProjectId, PlanningPermissions.ActivityManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ActivityDto>(access.Error);
        if (!Matches(activity.RowVersion, expectedRowVersion))
            return Result.Failure<ActivityDto>(PreconditionFailed());

        var schedule = await LoadAsync(activity.ScheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ActivityDto>(NotFound());

        try
        {
            activity.Update(request.NameAr, request.NameEn, request.DurationDays,
                request.PlannedQuantity, request.UnitCode, request.PlannedStart,
                request.PlannedFinish, request.IsPinned, request.ResponsibleUserId);
            schedule.MarkInputsChanged();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(activity));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<ActivityDto>(DomainError(violation.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ActivityDto>(PreconditionFailed());
        }
    }

    public async Task<Result> DeleteActivityAsync(
        Guid activityId,
        uint? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        var activity = await db.Activities.SingleOrDefaultAsync(x => x.Id == activityId, cancellationToken).ConfigureAwait(false);
        if (activity is null)
            return Result.Failure(ActivityNotFound());

        var access = await EnsureProjectAccessAsync(activity.ProjectId, PlanningPermissions.ActivityManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure(access.Error);
        if (!Matches(activity.RowVersion, expectedRowVersion))
            return Result.Failure(PreconditionFailed());

        var schedule = await LoadAsync(activity.ScheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure(NotFound());

        try
        {
            schedule.RemoveActivity(activityId);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure(DomainError(violation.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(PreconditionFailed());
        }
    }

    public async Task<Result<ActivityDependencyDto>> AddDependencyAsync(
        Guid successorActivityId,
        uint? expectedRowVersion,
        CreateDependencyRequest request,
        CancellationToken cancellationToken = default)
    {
        var successor = await db.Activities.SingleOrDefaultAsync(x => x.Id == successorActivityId, cancellationToken).ConfigureAwait(false);
        if (successor is null)
            return Result.Failure<ActivityDependencyDto>(ActivityNotFound());

        var schedule = await LoadAsync(successor.ScheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure<ActivityDependencyDto>(NotFound());
        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ActivityManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure<ActivityDependencyDto>(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure<ActivityDependencyDto>(PreconditionFailed());

        try
        {
            var dependency = ActivityDependency.Create(Guid.CreateVersion7(), schedule.TenantId,
                schedule.Id, schedule.ProjectId, request.PredecessorActivityId,
                successorActivityId, DependencyTypeNames.Parse(request.Type), request.LagDays);
            schedule.AddDependency(dependency);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ScheduleMapper.ToDto(dependency));
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result.Failure<ActivityDependencyDto>(Error.Validation(
                PlanningErrorCodes.DependencyInvalid,
                PlanningErrorCodes.English(PlanningErrorCodes.DependencyInvalid)));
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<ActivityDependencyDto>(DomainError(violation.Code));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Result.Failure<ActivityDependencyDto>(Error.Conflict(
                PlanningErrorCodes.DependencyDuplicate,
                PlanningErrorCodes.English(PlanningErrorCodes.DependencyDuplicate)));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<ActivityDependencyDto>(PreconditionFailed());
        }
    }

    public async Task<Result> RemoveDependencyAsync(
        Guid scheduleId,
        Guid dependencyId,
        uint? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        var schedule = await LoadAsync(scheduleId, cancellationToken).ConfigureAwait(false);
        if (schedule is null)
            return Result.Failure(NotFound());
        var access = await EnsureProjectAccessAsync(schedule.ProjectId, PlanningPermissions.ActivityManage, isWrite: true, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return Result.Failure(access.Error);
        if (!Matches(schedule.RowVersion, expectedRowVersion))
            return Result.Failure(PreconditionFailed());

        try
        {
            var dependency = schedule.Dependencies.SingleOrDefault(x => x.Id == dependencyId);
            if (dependency is null)
                return Result.Failure(Error.NotFound(PlanningErrorCodes.DependencyNotFound,
                    PlanningErrorCodes.English(PlanningErrorCodes.DependencyNotFound)));
            schedule.RemoveDependency(dependencyId);
            db.ActivityDependencies.Remove(dependency);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure(DomainError(violation.Code));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(PreconditionFailed());
        }
    }

    private async Task<Schedule?> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Schedules
            .Include(x => x.Activities)
            .Include(x => x.Dependencies)
            .SingleOrDefaultAsync(x => x.Id == id, ct)
            .ConfigureAwait(false);

    private async Task<Schedule?> LoadByProjectAsync(Guid projectId, CancellationToken ct) =>
        await db.Schedules
            .Include(x => x.Activities)
            .Include(x => x.Dependencies)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId, ct)
            .ConfigureAwait(false);

    private async Task<Result> EnsureProjectAccessAsync(
        Guid projectId,
        string permission,
        bool isWrite,
        CancellationToken ct) =>
        await projectContext.EnsureAccessAsync(projectId, isWrite, permission, ct).ConfigureAwait(false);

    private static bool Matches(uint current, uint? expected) => expected is null || current == expected;

    private static Error NotFound() => Error.NotFound(PlanningErrorCodes.ScheduleNotFound,
        PlanningErrorCodes.English(PlanningErrorCodes.ScheduleNotFound));

    private static Error ActivityNotFound() => Error.NotFound(PlanningErrorCodes.ActivityNotFound,
        PlanningErrorCodes.English(PlanningErrorCodes.ActivityNotFound));

    private static Error PreconditionFailed() => Error.PreconditionFailed(
        "concurrency.precondition_failed", "The resource changed since it was read.");

    private static Error DomainError(string code) => code switch
    {
        "planning.schedule_frozen" => Error.Conflict(code, PlanningErrorCodes.English(code)),
        "planning.activity_duplicate" or "planning.dependency_duplicate" or "planning.dependency_cycle" or
            "planning.activity_has_children" or "planning.activity_has_dependencies" =>
            Error.Conflict(code, PlanningErrorCodes.English(code)),
        "planning.activity_not_found" => Error.NotFound(code, PlanningErrorCodes.English(code)),
        "planning.dependency_not_found" => Error.NotFound(code, PlanningErrorCodes.English(code)),
        _ => Error.Validation(code, PlanningErrorCodes.English(code))
    };

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
