namespace Construction.Planning.Contracts.Dtos;

public sealed record PlanningSettingsDto(
    Guid ProjectId,
    string TimeZone,
    int DailyReportLockHour,
    uint RowVersion,
    bool ProgressAllowOver100 = false,
    bool VerificationRequired = true,
    bool PhotoRequiredForProgress = true,
    decimal PhotoRequiredMinDeltaPct = 5m);

public sealed record UpdatePlanningSettingsRequest(
    string TimeZone,
    int DailyReportLockHour,
    bool ProgressAllowOver100 = false,
    bool VerificationRequired = true,
    bool PhotoRequiredForProgress = true,
    decimal PhotoRequiredMinDeltaPct = 5m);
