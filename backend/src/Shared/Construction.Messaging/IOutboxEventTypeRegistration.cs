namespace Construction.Messaging;

/// <summary>Registers event payloads owned by one module with the shared outbox dispatcher.</summary>
public interface IOutboxEventTypeRegistration
{
    void RegisterEventTypes(IOutboxEventTypeRegistrar registry);
}

/// <summary>Small shared contract for mapping outbox type identifiers to payload types.</summary>
public interface IOutboxEventTypeRegistrar
{
    void RegisterEventType(string eventType, Type payloadType);
}
