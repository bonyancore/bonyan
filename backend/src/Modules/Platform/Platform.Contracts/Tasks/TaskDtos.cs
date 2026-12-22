namespace Construction.Platform.Contracts.Tasks;

public sealed record TaskUserDto(
    Guid Id,
    string? FullNameEn,
    string? FullNameAr,
    string? Email);

public sealed record TaskProjectDto(
    Guid Id,
    string? Code,
    string? NameEn,
    string? NameAr);

public sealed record TaskSourceDto(
    string Module,
    string EntityType,
    Guid EntityId,
    string? Code,
    string? Title,
    string? Link);

public sealed record TaskSummaryDto(
    Guid Id,
    string Number,
    string Kind,
    string? Title,
    string? TitleCode,
    IReadOnlyDictionary<string, string?>? TitleParams,
    string? Description,
    string Status,
    string Priority,
    DateOnly? DueDate,
    DateTimeOffset? SnoozedUntil,
    string? SnoozeReason,
    DateTimeOffset? CompletedAt,
    Guid? CompletedBy,
    string? CompletionNote,
    TaskUserDto Assignee,
    TaskUserDto? AssignedBy,
    TaskProjectDto? Project,
    TaskSourceDto? Source,
    int RowVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record TaskColumnCounts(
    int Todo,
    int Doing,
    int Waiting,
    int Done,
    int Total);

public sealed record TaskListResponse(
    IReadOnlyList<TaskSummaryDto> Items,
    TaskColumnCounts Counts,
    int DueToday,
    string? NextCursor);

public sealed record TaskCommentDto(
    Guid Id,
    Guid TaskId,
    TaskUserDto Author,
    string Body,
    string Visibility,
    IReadOnlyList<Guid>? MentionedUserIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt);

public sealed record TaskCommentListResponse(IReadOnlyList<TaskCommentDto> Items);

public sealed record TaskListFilter(
    string? Status = null,
    string? Kind = null,
    Guid? ProjectId = null,
    DateOnly? DueBefore = null,
    Guid? AssigneeId = null,
    string? Module = null,
    bool CompletedToday = false,
    string? Search = null,
    string? Cursor = null,
    int Limit = 50);
