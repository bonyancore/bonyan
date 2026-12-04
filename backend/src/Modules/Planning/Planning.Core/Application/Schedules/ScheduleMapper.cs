using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Domain.Schedules;

namespace Construction.Planning.Core.Application.Schedules;

public static class ScheduleMapper
{
    public static ScheduleDto ToDto(Schedule schedule) => new(
        schedule.Id,
        schedule.ProjectId,
        schedule.Name,
        schedule.StartDate,
        schedule.DataDate,
        schedule.FinishDate,
        schedule.IsDirty,
        schedule.Status.ToString().ToLowerInvariant(),
        unchecked((int)schedule.RowVersion),
        schedule.Activities.Where(activity => !activity.IsDeleted)
            .OrderBy(activity => activity.WbsCode, StringComparer.Ordinal)
            .Select(ToDto)
            .ToArray(),
        schedule.Dependencies.Select(ToDto).ToArray());

    public static ActivityDto ToDto(Activity activity) => new(
        activity.Id,
        activity.ScheduleId,
        activity.ProjectId,
        activity.WorkPackageId,
        activity.ZoneId,
        activity.ParentActivityId,
        activity.WbsCode,
        activity.ActivityCode,
        activity.NameAr,
        activity.NameEn,
        activity.Type.ToWireValue(),
        activity.DurationDays,
        activity.PlannedQuantity,
        activity.UnitCode,
        activity.PlannedStart,
        activity.PlannedFinish,
        activity.EarlyStart,
        activity.EarlyFinish,
        activity.LateStart,
        activity.LateFinish,
        activity.TotalFloatDays,
        activity.IsCritical,
        activity.IsPinned,
        activity.ResponsibleUserId,
        unchecked((int)activity.RowVersion));

    public static ActivityDependencyDto ToDto(ActivityDependency dependency) => new(
        dependency.Id,
        dependency.PredecessorActivityId,
        dependency.SuccessorActivityId,
        dependency.Type.ToWireValue(),
        dependency.LagDays);
}
