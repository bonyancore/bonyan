namespace Construction.Platform.Core.Application.Notifications;

/// <summary>
/// Lightweight ping pushed to connected clients when their inbox changes.
/// The client refetches inbox/unread count on receipt.
/// </summary>
public sealed record NotificationPing(DateTimeOffset At);

/// <summary>
/// Cross-process broadcaster used by the notification writer (Worker/API) and the SSE endpoint (API).
/// Production uses PostgreSQL LISTEN/NOTIFY via <c>PostgresNotificationBackplane</c>; in-memory
/// implementations are reserved for unit/smoke tests only.
/// </summary>
public interface INotificationBroadcaster
{
    IAsyncEnumerable<NotificationPing> Subscribe(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken);

    void Publish(Guid tenantId, Guid userId, NotificationPing ping);

    Task PublishAsync(
        Guid tenantId,
        Guid userId,
        NotificationPing ping,
        CancellationToken cancellationToken = default)
    {
        Publish(tenantId, userId, ping);
        return Task.CompletedTask;
    }
}
