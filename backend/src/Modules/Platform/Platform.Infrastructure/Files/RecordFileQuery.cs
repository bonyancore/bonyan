using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Files;

namespace Construction.Platform.Infrastructure.Files;

internal sealed class RecordFileQuery(IFileService files) : IRecordFileQuery
{
    public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(
        string entityType, Guid entityId, CancellationToken cancellationToken = default) =>
        files.ListByEntityAsync(entityType, entityId, cancellationToken);
}
