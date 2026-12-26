namespace Construction.Platform.Contracts.Files;

/// <summary>
/// Module-owned record-level read authorization policy for files linked to business records.
/// Each business module implements and registers one policy for its own entity types so Platform
/// never reads other module tables or introduces Platform -&gt; Module dependency cycles.
/// </summary>
public interface IFileLinkedRecordAccessPolicy
{
    bool CanHandle(string entityType);

    Task<bool> CanReadAsync(
        Guid tenantId,
        string entityType,
        Guid entityId,
        Guid userId,
        CancellationToken cancellationToken = default);
}
