using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Application.Imports;

/// <summary>
/// The import pipeline of PLT-210: upload → parse → preview → commit, with the state machine of spec 01
/// §5.5. Parsing always runs in the <c>platform_import_parse</c> job (D-210-1), so create answers 202.
/// </summary>
public interface IImportService
{
    /// <summary>Types the caller may run: filtered by the permission each type declares.</summary>
    Task<IReadOnlyList<ImportTypeDto>> ListTypesAsync(
        Func<string, Task<bool>> canRun,
        CancellationToken cancellationToken = default);

    Task<Result<ImportBatchDto>> CreateAsync(
        CreateImportRequest request,
        Stream file,
        string? fileName,
        string? contentType,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<ImportBatchDto?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ImportPreviewDto?> GetPreviewAsync(
        Guid id,
        int take = 200,
        CancellationToken cancellationToken = default);

    Task<Result<ImportBatchDto>> RemapAsync(
        Guid id,
        IReadOnlyDictionary<string, string> mapping,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<ImportCommitResultDto>> CommitAsync(
        Guid id,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<ImportBatchDto>> CancelAsync(
        Guid id,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<ImportBatchDto>> VerifyAsync(
        Guid id,
        bool verified,
        Guid actorId,
        CancellationToken cancellationToken = default);

    /// <summary>The Arabic error workbook for a batch that has errors.</summary>
    Task<Result<Stream>> BuildErrorFileAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Parses every batch waiting in <c>uploaded</c> for the current tenant (the parse job).</summary>
    Task<int> ParsePendingAsync(CancellationToken cancellationToken = default);

    /// <summary>Purges rows of batches committed more than 90 days ago (the purge job).</summary>
    Task<int> PurgeExpiredRowsAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}
