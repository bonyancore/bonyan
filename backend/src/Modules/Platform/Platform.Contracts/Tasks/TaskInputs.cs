namespace Construction.Platform.Contracts.Tasks;

public sealed record CreateTaskRequest(
    string? Title,
    string? Description,
    Guid? AssigneeId,
    Guid? ProjectId,
    DateOnly? DueDate,
    string? Priority,
    string? Kind,
    string? EntityType,
    Guid? EntityId,
    string? Link);

public sealed record CompleteTaskRequest(string? Note);

public sealed record SnoozeTaskRequest(DateTimeOffset SnoozedUntil, string? Reason);

public sealed record ReassignTaskRequest(Guid AssigneeId);

public sealed record CancelTaskRequest(string? Reason);

public sealed record UpdateTaskCommentRequest(string Body);

public sealed record CreateTaskCommentRequest(
    string Body,
    string? Visibility,
    IReadOnlyList<Guid>? MentionedUserIds);
