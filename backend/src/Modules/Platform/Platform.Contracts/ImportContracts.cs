namespace Construction.Platform.Contracts;

/// <summary>One importable column as the API describes it (spec 01 §4.10 <c>columns</c>).</summary>
public sealed record ImportColumnDto(
    string Key,
    string LabelAr,
    string LabelEn,
    string Type,
    bool Required,
    IReadOnlyList<string> Aliases,
    string? Example);

public sealed record ImportTypeDto(
    string Code,
    string OwnerModule,
    string NameAr,
    string NameEn,
    string Permission,
    IReadOnlyList<ImportColumnDto> Columns,
    bool SupportsSkipErrors,
    int MaxRows,
    bool RequiresSecondVerification,
    Guid? TemplateFileId);

/// <summary>Multipart form of <c>POST /imports</c> (spec 01 §7.8).</summary>
public sealed record CreateImportRequest(
    string TypeCode,
    Guid? ProjectId,
    string? Mode,
    string? SourceLabel,
    string? OptionsJson);

public sealed record ImportBatchDto(
    Guid Id,
    string Number,
    string ImportType,
    string Status,
    string Mode,
    Guid? ProjectId,
    Guid SourceFileId,
    string? SourceLabel,
    string? SourceSha256,
    int RowsTotal,
    int RowsOk,
    int RowsError,
    int RowsWarning,
    int RowsCommitted,
    string VerificationStatus,
    string? MappingJson,
    string? OptionsJson,
    Guid? ErrorReportFileId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CommittedAt);

public sealed record ImportRowDto(
    int RowNo,
    string Status,
    string? RawJson,
    string? ParsedJson,
    Guid? EntityId);

public sealed record ImportRowErrorDto(
    int RowNo,
    string? ColumnKey,
    string Severity,
    string Code,
    string MessageAr,
    string MessageEn);

public sealed record ImportPreviewDto(
    ImportBatchDto Batch,
    IReadOnlyList<ImportRowDto> Rows,
    IReadOnlyList<ImportRowErrorDto> Errors,
    bool HasMoreRows);

public sealed record ImportCommitResultDto(
    Guid Id,
    string Status,
    int RowsCommitted,
    Guid? ErrorReportFileId);

public sealed record RemapImportRequest(IReadOnlyDictionary<string, string> Mapping);
