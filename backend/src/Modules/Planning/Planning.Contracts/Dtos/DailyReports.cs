namespace Construction.Planning.Contracts.Dtos;

public sealed record CreateDailyReportRequest(Guid ProjectId, DateOnly ReportDate);
public sealed record DailyReportEquipmentInput(string Name, int Quantity, decimal? Hours = null);
public sealed record DailyReportDeliveryInput(Guid? MaterialId, string Description, decimal Quantity,
    string UnitCode, Guid? GoodsReceiptId = null);
public sealed record DailyReportVisitorInput(string Name, string? Organization, string? Purpose,
    int Count = 1);
public sealed record DailyReportBlockerInput(string Description, string? Severity = null);
public sealed record DailyReportQuantityLineInput(Guid ActivityId, decimal QuantityDone,
    string? UnitCode = null);
public sealed record EditDailyReportRequest(string? Weather, int ManpowerTotal, bool WorkStopped,
    string? SummaryNote,
    IReadOnlyList<DailyReportEquipmentInput>? Equipment = null,
    IReadOnlyList<DailyReportDeliveryInput>? Deliveries = null,
    IReadOnlyList<DailyReportVisitorInput>? Visitors = null,
    IReadOnlyList<DailyReportBlockerInput>? Blockers = null,
    IReadOnlyList<DailyReportQuantityLineInput>? QuantityLines = null);
public sealed record ReviewDailyReportRequest(string? Note);
public sealed record DailyReportDto(Guid Id, string ReportNo, Guid ProjectId, DateOnly ReportDate,
    Guid AuthorId, string? Weather, int ManpowerTotal, bool WorkStopped, string? SummaryNote,
    string? ReviewNote, string Status, bool IsLate, DateTimeOffset? SubmittedAt, Guid? ReviewedBy,
    DateTimeOffset? LockedAt, uint RowVersion,
    IReadOnlyList<DailyReportEquipmentInput>? Equipment = null,
    IReadOnlyList<DailyReportDeliveryInput>? Deliveries = null,
    IReadOnlyList<DailyReportVisitorInput>? Visitors = null,
    IReadOnlyList<DailyReportBlockerInput>? Blockers = null,
    IReadOnlyList<DailyReportQuantityLineInput>? QuantityLines = null);
