namespace Construction.Platform.Contracts.Tasks;

/// <summary>Reference to a source record owned by a business module.</summary>
public readonly record struct TaskSourceRef(string EntityType, Guid EntityId);

/// <summary>Safe source-record label for task cards. Code is the record number; Title is the display label.</summary>
public sealed record TaskSourceTitle(string? Code, string? Title);

/// <summary>
/// Module-owned read-only lookup for source-record titles. Each business module implements and
/// registers one provider for its own entity types so Platform never reads other module tables.
/// </summary>
public interface ITaskSourceTitleProvider
{
    bool CanHandle(string entityType);

    Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default);
}

/// <summary>Aggregates all registered module providers for Platform task enrichment.</summary>
public interface ITaskSourceTitleLookup
{
    Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Module-owned record-level visibility check for source records. Each business module applies its own
/// record rules (record exists, project access, requester-only records) so Platform hides source details
/// the user may not see even when the user has the module view permission.
/// </summary>
public interface ITaskSourceAccessProvider
{
    bool CanHandle(string entityType);

    Task<IReadOnlySet<TaskSourceRef>> GetInaccessibleAsync(
        Guid tenantId,
        Guid actorId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default);
}

/// <summary>Aggregates record-level access checks from all registered module providers.</summary>
public interface ITaskSourceAccessLookup
{
    Task<IReadOnlySet<TaskSourceRef>> GetInaccessibleAsync(
        Guid tenantId,
        Guid actorId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default);
}
