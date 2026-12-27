namespace Construction.Platform.Core.Application.Notifications;

/// <summary>
/// Lightweight ping pushed to connected clients when their inbox changes.
/// The client refetches inbox/unread count on receipt.
/// </summary>
public sealed record NotificationPing(DateTimeOffset At);

/// <summary>
/// In-process broadcaster used by the SSE endpoint. Single-instance only;
/// a multi-instance deployment needs a backplane (e.g. Redis).
/// </summary>
public interface INotificationBroadcaster
{
    IAsyncEnumerable<NotificationPing> Subscribe(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken);

    void Publish(Guid tenantId, Guid userId, NotificationPing ping);
}