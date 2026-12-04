using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Domain.Imports;

namespace Construction.Platform.Core.Application.Imports;

/// <summary>The value type a column carries after parsing (spec 01 §4.10 <c>columns.type</c>).</summary>
public enum ImportColumnType
{
    Text,
    Number,
    WholeNumber,
    Boolean,
    Date,
    Identifier
}

/// <summary>One declared column of an import type, with its Arabic and English labels and aliases.</summary>
public sealed record ImportColumn(
    string Key,
    string LabelAr,
    string LabelEn,
    ImportColumnType Type,
    bool Required = false,
    IReadOnlyList<string>? Aliases = null,
    string? Example = null)
{
    /// <summary>The key plus both labels plus the aliases: a header may be written in either language.</summary>
    public IReadOnlyList<string> AllNames =>
        Aliases is { Count: > 0 }
            ? [Key, LabelAr, LabelEn, .. Aliases]
            : [Key, LabelAr, LabelEn];
}

/// <summary>One parsed row as the handler sees it: raw cells plus the typed values.</summary>
public sealed record ImportRowInput(
    int RowNo,
    IReadOnlyDictionary<string, string?> Raw,
    IReadOnlyDictionary<string, object?> Parsed);

/// <summary>One message produced by a handler; the catalogue renders the Arabic and English text.</summary>
public sealed record ImportValidationIssue(
    int RowNo,
    string? ColumnKey,
    string Code,
    ImportSeverity Severity = ImportSeverity.Error,
    IReadOnlyDictionary<string, string>? Params = null);

public sealed record ImportValidationResult(IReadOnlyList<ImportValidationIssue> Issues)
{
    public static ImportValidationResult Clean { get; } = new([]);

    public bool HasErrors => Issues.Any(issue => issue.Severity == ImportSeverity.Error);
}

/// <summary>Who imports, for which project, with which options, and in which mode.</summary>
public sealed record ImportContext(
    TenantId TenantId,
    Guid ActorId,
    Guid? ProjectId,
    ImportMode Mode,
    IReadOnlyDictionary<string, string>? Options);

/// <summary>
/// Contract every module implements to make a record type importable (PLT-210). Platform owns the
/// pipeline; the handler owns the rules and the writes, and never lets Platform touch its tables.
/// </summary>
public interface IImportTypeHandler
{
    string Code { get; }

    string OwnerModule { get; }

    string PermissionCode { get; }

    string NameAr { get; }

    string NameEn { get; }

    IReadOnlyList<ImportColumn> Columns { get; }

    bool SupportsSkipErrors { get; }

    int MaxRows { get; }

    bool RequiresSecondVerification { get; }

    /// <summary>
    /// Validates a whole page at once: a handler must not query per row. <c>context.Options</c> carries
    /// the type-specific settings (for example the target budget id).
    /// </summary>
    Task<ImportValidationResult> ValidateAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes one chunk of at most 1,000 rows inside the platform's transaction and returns the created
    /// record ids, aligned with <paramref name="rows"/>. Throwing rolls the whole chunk back.
    /// </summary>
    Task<IReadOnlyList<Guid>> CommitChunkAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken cancellationToken = default);
}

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
