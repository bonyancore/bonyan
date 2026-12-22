using Construction.Docs.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Docs.Core.Application;

public interface IDocumentService
{
    Task<Result<DocumentDetail>> RegisterAsync(Guid actorId, RegisterDocumentRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<DocumentListItem>>> ListAsync(Guid? projectId, string? status, CancellationToken cancellationToken = default);
    Task<Result<DocumentDetail>> GetAsync(Guid documentId, CancellationToken cancellationToken = default);
    Task<Result<DocumentRevisionDto>> AddRevisionAsync(Guid actorId, Guid documentId, AddDocumentRevisionRequest request, CancellationToken cancellationToken = default);
    Task<Result<DocumentDetail>> RecordDecisionAsync(Guid actorId, Guid documentId, Guid revisionId, RecordDocumentDecisionRequest request, CancellationToken cancellationToken = default);
    Task<Result<DocumentDetail>> VoidAsync(Guid actorId, Guid documentId, CancellationToken cancellationToken = default);
}
