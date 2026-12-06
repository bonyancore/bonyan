using Construction.Kernel;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Core.Domain.Imports;

/// <summary>Spec 01 §5.5: the import batch state machine.</summary>
public enum ImportBatchStatus
{
    Uploaded,
    Parsing,
    PreviewReady,
    Committing,
    Committed,
    Failed,
    Cancelled
}

public enum ImportMode
{
    AllOrNothing,
    SkipErrors
}

public enum ImportVerificationStatus
{
    Unverified,
    Verified,
    Rejected
}

public enum ImportRowStatus
{
    Ok,
    Warning,
    Error,
    Skipped,
    Committed
}

public enum ImportSeverity
{
    Error,
    Warning
}

/// <summary>
/// Legal transitions of spec 01 §5.5. Anything not listed here is a 409
/// <c>platform.import_invalid_state</c>.
/// </summary>
public static class ImportBatchRules
{
    public static bool CanStartParsing(ImportBatchStatus status) =>
        status is ImportBatchStatus.Uploaded or ImportBatchStatus.PreviewReady;

    public static bool CanCommit(ImportBatchStatus status) =>
        status is ImportBatchStatus.PreviewReady or ImportBatchStatus.Committing;

    public static bool CanCancel(ImportBatchStatus status) =>
        status is ImportBatchStatus.Uploaded or ImportBatchStatus.PreviewReady;

    public static bool IsTerminal(ImportBatchStatus status) =>
        status is ImportBatchStatus.Committed or ImportBatchStatus.Cancelled;

    public static string ToWire(ImportBatchStatus status) => status switch
    {
        ImportBatchStatus.Uploaded => "uploaded",
        ImportBatchStatus.Parsing => "parsing",
        ImportBatchStatus.PreviewReady => "preview_ready",
        ImportBatchStatus.Committing => "committing",
        ImportBatchStatus.Committed => "committed",
        ImportBatchStatus.Failed => "failed",
        _ => "cancelled"
    };

    public static string ToWire(ImportMode mode) =>
        mode == ImportMode.SkipErrors ? "skip_errors" : "all_or_nothing";

    public static string ToWire(ImportVerificationStatus status) => status switch
    {
        ImportVerificationStatus.Verified => "verified",
        ImportVerificationStatus.Rejected => "rejected",
        _ => "unverified"
    };

    public static string ToWire(ImportRowStatus status) => status switch
    {
        ImportRowStatus.Ok => "ok",
        ImportRowStatus.Warning => "warning",
        ImportRowStatus.Error => "error",
        ImportRowStatus.Skipped => "skipped",
        _ => "committed"
    };
}

/// <summary>
/// One import batch (spec 01 §4.10). The aggregate owns the state machine and the counters; the
/// parser and the commit pipeline only call its transitions, so an illegal step can never be stored.
/// </summary>
public sealed class ImportBatch
{
    private ImportBatch()
    {
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public string ImportType { get; private set; } = string.Empty;

    public Guid? ProjectId { get; private set; }

    public Guid SourceFileId { get; private set; }

    public string? SourceLabel { get; private set; }

    public ImportBatchStatus Status { get; private set; }

    public ImportMode Mode { get; private set; }

    public string? Mapping { get; private set; }

    public string? Options { get; private set; }

    public int RowsTotal { get; private set; }

    public int RowsOk { get; private set; }

    public int RowsError { get; private set; }

    public int RowsWarning { get; private set; }

    public int RowsCommitted { get; private set; }

    public ImportVerificationStatus VerificationStatus { get; private set; }

    public Guid? VerifiedBy { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CommittedAt { get; private set; }

    public Guid? ErrorReportFileId { get; private set; }

    public Guid? CommittedBy { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>SHA-256 of the uploaded bytes, so the same file uploaded twice is traceable.</summary>
    public string? SourceSha256 { get; private set; }

    public static ImportBatch Create(
        Guid id,
        TenantId tenantId,
        string number,
        string importType,
        Guid sourceFileId,
        ImportMode mode,
        Guid? projectId,
        string? sourceLabel,
        string? options,
        string? sourceSha256,
        Guid actorId,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(importType);
        if (sourceFileId == Guid.Empty)
        {
            throw new ArgumentException("A source file is required.", nameof(sourceFileId));
        }

        return new ImportBatch
        {
            Id = id,
            TenantId = tenantId,
            Number = number.Trim(),
            ImportType = importType.Trim(),
            SourceFileId = sourceFileId,
            SourceLabel = Truncate(sourceLabel, 500),
            Mode = mode,
            ProjectId = projectId,
            Options = options,
            SourceSha256 = sourceSha256,
            Status = ImportBatchStatus.Uploaded,
            VerificationStatus = ImportVerificationStatus.Unverified,
            CreatedBy = actorId == Guid.Empty ? null : actorId,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void SetMapping(string? mapping, DateTimeOffset now)
    {
        Mapping = mapping;
        UpdatedAt = now;
    }

    public void MarkParsing(DateTimeOffset now)
    {
        Ensure(ImportBatchRules.CanStartParsing(Status), "the batch cannot be parsed from its current state");
        Status = ImportBatchStatus.Parsing;
        StartedAt ??= now;
        UpdatedAt = now;
    }

    public void MarkPreviewReady(int rowsTotal, int rowsOk, int rowsError, int rowsWarning, DateTimeOffset now)
    {
        Ensure(Status == ImportBatchStatus.Parsing, "the batch is not parsing");
        Status = ImportBatchStatus.PreviewReady;
        RowsTotal = rowsTotal;
        RowsOk = rowsOk;
        RowsError = rowsError;
        RowsWarning = rowsWarning;
        UpdatedAt = now;
    }

    public void MarkFailed(DateTimeOffset now)
    {
        Status = ImportBatchStatus.Failed;
        UpdatedAt = now;
    }

    /// <summary>
    /// preview_ready → committing. The conditional update in the store makes this the single winner of
    /// a double commit; the second caller reads <c>committing</c> and gets 409.
    /// </summary>
    public void MarkCommitting(DateTimeOffset now)
    {
        Ensure(Status == ImportBatchStatus.PreviewReady, "the batch is not ready to commit");
        Status = ImportBatchStatus.Committing;
        UpdatedAt = now;
    }

    public void MarkCommitted(int rowsCommitted, Guid actorId, DateTimeOffset now)
    {
        Ensure(Status == ImportBatchStatus.Committing, "the batch is not committing");
        Status = ImportBatchStatus.Committed;
        RowsCommitted = rowsCommitted;
        CommittedBy = actorId == Guid.Empty ? null : actorId;
        CommittedAt = now;
        UpdatedAt = now;
    }

    public void Cancel(DateTimeOffset now)
    {
        Ensure(ImportBatchRules.CanCancel(Status), "only an uploaded or preview-ready batch can be cancelled");
        Status = ImportBatchStatus.Cancelled;
        UpdatedAt = now;
    }

    public void SetErrorReportFile(Guid fileId, DateTimeOffset now)
    {
        ErrorReportFileId = fileId;
        UpdatedAt = now;
    }

    public void Verify(Guid actorId, ImportVerificationStatus status, DateTimeOffset now)
    {
        if (status == ImportVerificationStatus.Unverified)
        {
            throw new ArgumentException("Verification cannot be set back to unverified.", nameof(status));
        }

        VerificationStatus = status;
        VerifiedBy = actorId == Guid.Empty ? null : actorId;
        VerifiedAt = now;
        UpdatedAt = now;
    }

    private static void Ensure(bool condition, string reason)
    {
        if (!condition)
        {
            throw new DomainRuleViolation(
                "platform.import_invalid_state",
                $"Invalid import state transition: {reason}.");
        }
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, max)];
}
