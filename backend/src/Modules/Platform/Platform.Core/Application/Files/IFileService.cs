using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Application.Files;

public interface IFileService
{
    Task<Result<CreateUploadResponse>> CreateUploadAsync(
        CreateUploadRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<CompleteUploadResponse>> CompleteUploadAsync(
        Guid fileId,
        Guid actorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores upload bytes through the API instead of a browser-fetchable pre-signed URL. Development
    /// storage uses this path because its in-memory storage URL cannot be opened by the browser.
    /// </summary>
    Task<Result<FileMetadataDto>> UploadContentAsync(
        Guid fileId,
        Guid actorId,
        Stream content,
        long sizeBytes,
        CancellationToken cancellationToken = default);

    Task<FileMetadataDto?> GetAsync(Guid fileId, CancellationToken cancellationToken = default);

    Task<Result<FileDownloadResponse>> DownloadAsync(
        Guid fileId,
        Guid actorId,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<FileMetadataDto>> DeleteAsync(
        Guid fileId,
        Guid actorId,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<FileLinkDto>> AddLinkAsync(
        Guid fileId,
        CreateFileLinkRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FileLinkDto>> ListLinksAsync(
        Guid fileId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the scan state machine. An unavailable scanner leaves the file in scanning until the
    /// 30-minute policy expires, then quarantines it with <c>scan_unavailable</c>.
    /// </summary>
    Task<Result<FileMetadataDto>> ScanAsync(Guid fileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes bytes the server generated (an import source) at the file's own storage key and moves the
    /// row to <c>uploaded</c>. The caller owns the transaction-free flow; the scan status is unchanged.
    /// </summary>
    /// <summary>Opens the stored bytes for a server-side consumer (the import parser).</summary>
    Task<Result<Stream>> OpenContentAsync(Guid fileId, CancellationToken cancellationToken = default);

    Task<Result<FileMetadataDto>> StoreContentAsync(
        Guid fileId,
        Stream content,
        long sizeBytes,
        string? sha256,
        CancellationToken cancellationToken = default);
}
