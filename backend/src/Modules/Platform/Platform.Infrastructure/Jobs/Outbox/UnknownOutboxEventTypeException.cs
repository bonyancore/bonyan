namespace Construction.Platform.Infrastructure.Jobs.Outbox;

/// <summary>
/// Thrown when the outbox consumer registry receives an unregistered event type or a payload
/// that deserializes to <c>null</c>. Treated as non-transient and dead-lettered immediately.
/// </summary>
public sealed class UnknownOutboxEventTypeException : Exception
{
    public string EventType { get; }
    public Guid MessageId { get; }

    public UnknownOutboxEventTypeException()
    {
        EventType = string.Empty;
    }

    public UnknownOutboxEventTypeException(string message)
        : base(message)
    {
        EventType = string.Empty;
    }

    public UnknownOutboxEventTypeException(string message, Exception innerException)
        : base(message, innerException)
    {
        EventType = string.Empty;
    }

    public UnknownOutboxEventTypeException(string eventType, Guid messageId, string message)
        : base(message)
    {
        EventType = eventType;
        MessageId = messageId;
    }
}
