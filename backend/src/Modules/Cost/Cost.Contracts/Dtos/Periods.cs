namespace Construction.Cost.Contracts;

/// <summary>
/// One cost period as the API returns it. <see cref="SnapshotVersion"/> tells a caller how many times
/// the period has been closed, so a client can tell a first close from a re-close.
/// </summary>
public sealed record CostPeriodDto(
    Guid Id,
    Guid ProjectId,
    int Year,
    int Month,
    string Status,
    Guid? PreparedBy,
    DateTimeOffset? PreparedAt,
    Guid? ClosedBy,
    DateTimeOffset? ClosedAt,
    Guid? ReopenedBy,
    DateTimeOffset? ReopenedAt,
    string? ReopenReason,
    int SnapshotVersion,
    int RowVersion);

/// <summary>Body of <c>POST /periods/{id}/reopen</c>. The reason is mandatory.</summary>
public sealed record ReopenPeriodRequest(string? Reason);

/// <summary>
/// Body of <c>POST /periods</c>: get-or-create the period for a project month. The caller never sends
/// the status, the preparer or the snapshot version; those are server-owned.
/// </summary>
public sealed record CreatePeriodRequest(Guid ProjectId, int Year, int Month);
