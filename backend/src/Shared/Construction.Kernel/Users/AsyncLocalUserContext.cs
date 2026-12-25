namespace Construction.Kernel.Users;

/// <summary>
/// Sets and scopes the ambient <see cref="IUserContext"/> for background and Worker execution.
/// Mirrors <see cref="Construction.Kernel.Tenancy.ITenantSetter"/> using <see cref="AsyncLocal{T}"/>.
/// </summary>
public interface IUserContextSetter
{
    /// <summary>
    /// Enters an ambient actor scope for the current async execution flow.
    /// Pass a valid non-empty <see cref="Guid"/> for an authenticated user actor, or <c>null</c>
    /// for a system actor (unauthenticated). Throws <see cref="ArgumentException"/> if
    /// <paramref name="actorId"/> is <see cref="Guid.Empty"/>.
    /// </summary>
    IDisposable BeginScope(Guid? actorId);

    /// <summary>
    /// Enters an explicit system (non-human) actor scope, clearing any outer ambient user actor
    /// for the duration of the scope and restoring the previous value on disposal.
    /// </summary>
    IDisposable BeginSystemScope();
}

/// <summary>
/// <see cref="AsyncLocal{T}"/>-backed <see cref="IUserContext"/> and <see cref="IUserContextSetter"/>
/// used by the Worker host and tests. Uses an instance-scoped <see cref="AsyncLocal{T}"/> so each
/// singleton host instance isolates async execution flows while allowing independent instances in tests.
/// </summary>
public sealed class AsyncLocalUserContext : IUserContext, IUserContextSetter
{
    private readonly AsyncLocal<Guid?> _currentUserId = new();

    public bool IsAuthenticated => _currentUserId.Value.HasValue;

    public Guid? UserId => _currentUserId.Value;

    public IDisposable BeginScope(Guid? actorId)
    {
        if (actorId.HasValue && actorId.Value == Guid.Empty)
        {
            throw new ArgumentException(
                "ActorId cannot be Guid.Empty. Pass null for system execution or a valid non-empty user Guid.",
                nameof(actorId));
        }

        var previous = _currentUserId.Value;
        _currentUserId.Value = actorId;
        return new Scope(() => _currentUserId.Value = previous);
    }

    public IDisposable BeginSystemScope() => BeginScope(null);

    private sealed class Scope(Action onDispose) : IDisposable
    {
        private Action? _onDispose = onDispose;

        public void Dispose()
        {
            Interlocked.Exchange(ref _onDispose, null)?.Invoke();
        }
    }
}

