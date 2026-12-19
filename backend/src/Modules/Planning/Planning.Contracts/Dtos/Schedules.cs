namespace Construction.Planning.Contracts.Dtos;

public sealed record CreateScheduleRequest(string Name, DateOnly StartDate, DateOnly DataDate);

public sealed record UpdateScheduleRequest(string Name, DateOnly? StartDate, DateOnly? DataDate);

public sealed record ImportScheduleRequest(string Csv);

public sealed record CreateActivityRequest(
    string WbsCode,
    string ActivityCode,
    string? NameAr,
    string? NameEn,
    string Type,
    int DurationDays,
    Guid? WorkPackageId = null,
    Guid? ZoneId = null,
    Guid? ParentActivityId = null,
    decimal? PlannedQuantity = null,
    string? UnitCode = null,
    DateOnly? PlannedStart = null,
    DateOnly? PlannedFinish = null,
    Guid? ResponsibleUserId = null);

public sealed record UpdateActivityRequest(
    string? NameAr,
    string? NameEn,
    int DurationDays,
    decimal? PlannedQuantity,
    string? UnitCode,
    DateOnly? PlannedStart,
    DateOnly? PlannedFinish,
    bool IsPinned,
    Guid? ResponsibleUserId);

public sealed record CreateDependencyRequest(Guid PredecessorActivityId, string Type, int LagDays = 0);

public sealed record ScheduleDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    DateOnly StartDate,
    DateOnly DataDate,
    DateOnly? FinishDate,
    bool IsDirty,
    string Status,
    int RowVersion,
    IReadOnlyList<ActivityDto> Activities,
    IReadOnlyList<ActivityDependencyDto> Dependencies);

public sealed record ActivityDto(
    Guid Id,
    Guid ScheduleId,
    Guid ProjectId,
    Guid? WorkPackageId,
    Guid? ZoneId,
    Guid? ParentActivityId,
    string WbsCode,
    string ActivityCode,
    string? NameAr,
    string? NameEn,
    string Type,
    int DurationDays,
    decimal? PlannedQuantity,
    string? UnitCode,
    DateOnly? PlannedStart,
    DateOnly? PlannedFinish,
    DateOnly? EarlyStart,
    DateOnly? EarlyFinish,
    DateOnly? LateStart,
    DateOnly? LateFinish,
    int? TotalFloatDays,
    bool IsCritical,
    bool IsPinned,
    Guid? ResponsibleUserId,
    int RowVersion);

public sealed record ActivityDependencyDto(
    Guid Id,
    Guid PredecessorActivityId,
    Guid SuccessorActivityId,
    string Type,
    int LagDays);
