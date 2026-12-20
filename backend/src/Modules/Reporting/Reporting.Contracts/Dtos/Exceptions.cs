using System.Text.Json.Serialization;

namespace Construction.Reporting.Contracts.Dtos;

public sealed record ExceptionDto(
    Guid Id,
    string RuleCode,
    string Category,
    string Severity,
    string State,
    Guid ProjectId,
    Guid? WorkPackageId,
    string RefType,
    Guid RefId,
    string TitleAr,
    string TitleEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? MeasureAmount,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    DateOnly? SnoozedUntil,
    int RowVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ResolvedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResolvedReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AcknowledgedBy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? AcknowledgedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? DismissedBy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DismissedReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OwnerId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Explanation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? DueAt = null);

public sealed record ExceptionSummaryDto(string Severity, string Category, int Count);

public sealed record SnoozeExceptionRequest(DateOnly Until, string? Reason);

public sealed record DismissExceptionRequest(string? Reason);

public sealed record ExceptionRuleDto(
    string RuleCode,
    string Category,
    string NameAr,
    string NameEn,
    bool IsEnabled,
    decimal Threshold1,
    decimal? Threshold2,
    bool IsOverridden,
    string? OverrideReason);

public sealed record ExceptionRuleOverrideInput(
    string RuleCode,
    bool? IsEnabled,
    decimal? Threshold1,
    decimal? Threshold2,
    string? Reason);

public sealed record UpdateProjectExceptionRulesRequest(IReadOnlyList<ExceptionRuleOverrideInput> Rules);

public sealed record ApprovalBacklogRowDto(
    Guid InstanceId,
    string RecordType,
    Guid RecordId,
    Guid? ProjectId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Currency,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    IReadOnlyList<Guid> ApproverIds,
    decimal WaitingHours,
    bool IsOverdue);

public sealed record BacklogSummaryRowDto(
    string Key,
    int Count,
    int OverdueCount,
    decimal AvgWaitHours,
    decimal OldestWaitHours);
