namespace Construction.Messaging;

/// <summary>
/// Non-generic base contract for integration event consumers declaring their owning module code
/// (Spec 17 §6 BR-CTL-05, Spec 20 §5 &amp; §6).
/// </summary>
public interface IEventConsumer
{
    string ModuleCode { get; }
}

/// <summary>
/// Handler interface for consuming strongly-typed integration events.
/// </summary>
/// <typeparam name="TEvent">The event payload type.</typeparam>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Prescribed by architecture recipe")]
public interface IEventHandler<TEvent> : IEventConsumer
{
    Task HandleAsync(EventEnvelope<TEvent> envelope, CancellationToken cancellationToken = default);
}
