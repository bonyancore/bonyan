namespace Construction.Platform.Contracts;

/// <summary>
/// Read-only port that lists the files linked to a business record in the active tenant.
/// Lets modules show attachments without referencing Platform.Core (ADR-001).
/// </summary>
public interface IRecordFileQuery
{
    Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default);
}
