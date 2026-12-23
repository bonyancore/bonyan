namespace Construction.Platform.Contracts.Tasks;

/// <summary>
/// Product rules for tasks created from a business event. The gateway picks the first active
/// project member whose role matches <see cref="AssigneeRoles"/>, in order. It creates no task
/// when no member matches.
/// </summary>
public sealed record SystemTaskRequest(
    Guid TenantId,
    Guid ProjectId,
    string SourceKey,
    string Kind,
    string Title,
    string EntityType,
    Guid EntityId,
    IReadOnlyList<string> AssigneeRoles,
    Guid ActorId,
    string? SourceNumber = null,
    string? SourceTitle = null,
    string? Link = null,
    DateOnly? DueDate = null,
    string Priority = "normal",
    string? Description = null);

/// <summary>Idempotent system-task projection used by business modules.</summary>
public interface ISystemTaskGateway
{
    Task<bool> EnsureSystemTaskAsync(
        SystemTaskRequest request,
        CancellationToken cancellationToken = default);

    Task<int> ResolveSystemTaskAsync(
        Guid tenantId,
        string sourceKey,
        string? note = null,
        Guid? actorId = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Read-only project label lookup, implemented by Core so Platform does not read Core tables.</summary>
public interface ITaskProjectLookup
{
    Task<IReadOnlyDictionary<Guid, TaskProjectDto>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> projectIds,
        CancellationToken cancellationToken = default);
}
