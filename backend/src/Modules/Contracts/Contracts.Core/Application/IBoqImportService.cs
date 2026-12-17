using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Contracts.Core.Application;

public interface IBoqImportService
{
    Task<Result<ImportBatchDto>> UploadAsync(
        Guid contractId,
        Guid actorId,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken ct = default);

    Task<Result<ImportPreviewDto>> PreviewAsync(
        Guid actorId,
        Guid contractId,
        Guid batchId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<BoqImportCommitSummaryDto>> CommitAsync(
        Guid contractId,
        Guid batchId,
        Guid actorId,
        CommitBoqImportRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);
}
