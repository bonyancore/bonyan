namespace Construction.Cost.Integration.Tests.Outbox;

/// <summary>
/// One <c>platform.outbox</c> row, read with raw SQL so an assertion is about the table itself
/// rather than about a repository method having been called.
/// </summary>
internal sealed record OutboxRow(
    Guid Id,
    Guid TenantId,
    string Type,
    Guid AggregateId,
    long AggregateVersion,
    string Payload,
    DateTimeOffset OccurredAt,
    int Attempts,
    DateTimeOffset NextAttemptAt,
    DateTimeOffset? DispatchedAt,
    DateTimeOffset? DeadAt,
    Guid? ProjectId);
