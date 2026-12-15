namespace Construction.Planning.Contracts.Dtos;

public sealed record CreateBaselineRequest(string Name, string? ChangeReason = null, string? ReasonCategory = null);

public sealed record ApproveBaselineRequest(string? ChangeReason = null);

public sealed record BaselineDto(
    Guid Id, Guid ProjectId, Guid ScheduleId, string BaselineNo, string Name, int Version, string Status,
    bool IsCurrent, string? ChangeReason, string? ReasonCategory, string? WeightBasis, DateTime? ApprovedAt,
    int RowVersion, IReadOnlyList<BaselineActivityDto>? Activities);

public sealed record BaselineActivityDto(
    Guid ActivityId, string ActivityCode, Guid? WorkPackageId, string Type, DateOnly? PlannedStart,
    DateOnly? PlannedFinish, int DurationDays, decimal Weight);

public sealed record PlannedProgressDto(Guid ProjectId, Guid? WorkPackageId, DateOnly AsOf, decimal? PlannedPct);
