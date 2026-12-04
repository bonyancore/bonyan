namespace Construction.Platform.Contracts.Audit;

public sealed record AuditLogItemDto(
    Guid Id,
    long ChainSeq,
    DateTimeOffset At,
    Guid? UserId,
    string ActorType,
    string ModuleCode,
    string EntityType,
    Guid? EntityId,
    Guid? ProjectId,
    string Action,
    string[]? ChangedFields,
    string? Before,
    string? After,
    string? Reason,
    string? Ip,
    string? UserAgent,
    Guid? CorrelationId,
    short HashVersion);

public sealed record AuditSearchFilter(
    Guid? UserId = null,
    string? EntityType = null,
    Guid? EntityId = null,
    string? Action = null,
    Guid? ProjectId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    DateTimeOffset? CursorAt = null,
    Guid? CursorId = null,
    int Limit = 50);

public sealed record AuditSearchPageDto(
    IReadOnlyList<AuditLogItemDto> Items,
    bool HasMore,
    DateTimeOffset? NextCursorAt,
    Guid? NextCursorId);

public sealed record AuditVerifyChainRequest(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null);

public sealed record AuditChainVerifyResultDto(
    bool Ok,
    string VerificationScope,
    long? RangeStartSeq,
    long? RangeEndSeq,
    int CheckedCount,
    bool LeadingBoundaryVerified,
    bool TrailingBoundaryVerified,
    Guid? FirstBrokenId,
    string? FailureReason);

