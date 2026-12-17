using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Imports;

namespace Construction.Platform.Core.Application.Imports;

/// <summary>Reads one source file into mapped rows (Infrastructure only: Core holds no parsing code).</summary>
public interface IImportFileReader
{
    Task<ImportParseResult> ReadAsync(
        Stream content,
        string? contentType,
        string fileName,
        IReadOnlyList<ImportColumn> columns,
        IReadOnlyDictionary<string, string>? explicitMapping,
        int maxRows,
        CancellationToken cancellationToken = default);
}

public sealed record ImportRawRow(
    int RowNo,
    IReadOnlyDictionary<string, string?> Cells,
    IReadOnlyDictionary<string, object?> Parsed,
    bool FormulaIgnored);

public sealed record ImportParseResult(
    IReadOnlyList<ImportRawRow> Rows,
    IReadOnlyDictionary<string, string> Mapping,
    IReadOnlyList<string> UnmappedRequiredColumns,
    int RowsInFile,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<ImportValidationIssue> Issues);

/// <summary>
/// Writes the uploaded bytes to the object store. PLT-207's port is presigned-upload based, so an
/// import needs this narrow server-side write path; a deployment without a provider fails closed.
/// </summary>
public interface IObjectWriter
{
    Task<string> WriteAsync(
        string storageKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default);
}

/// <summary>Raised when a configured capability is missing; mapped to 503, never silently degraded.</summary>
public sealed class PlatformCapabilityUnavailableException(string message) : Exception(message)
{
}

public interface IImportClock
{
    DateTimeOffset UtcNow { get; }
}

public static class ImportResultExtensions
{
    public static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation(code, message));
}
