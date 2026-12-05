namespace Construction.Planning.Contracts.Dtos;

public sealed record CreateDailyReportRequest(Guid ProjectId, DateOnly ReportDate);
public sealed record EditDailyReportRequest(string? Weather, int ManpowerTotal, bool WorkStopped, string? SummaryNote);
public sealed record ReviewDailyReportRequest(string? Note);
public sealed record DailyReportDto(Guid Id, string ReportNo, Guid ProjectId, DateOnly ReportDate,
    Guid AuthorId, string? Weather, int ManpowerTotal, bool WorkStopped, string? SummaryNote,
    string? ReviewNote, string Status, bool IsLate, DateTimeOffset? SubmittedAt, Guid? ReviewedBy,
    uint RowVersion);
