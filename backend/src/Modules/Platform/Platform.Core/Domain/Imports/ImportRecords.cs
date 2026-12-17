using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Domain.Imports;

/// <summary>One parsed row of a batch (spec 01 §4.10). Unique per <c>(batch_id, row_no)</c>.</summary>
public sealed class ImportRow
{
    private ImportRow()
    {
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid BatchId { get; private set; }

    public int RowNo { get; private set; }

    public string Raw { get; private set; } = "{}";

    public string? Parsed { get; private set; }

    public ImportRowStatus Status { get; private set; }

    public Guid? EntityId { get; private set; }

    public static ImportRow Create(
        Guid id,
        TenantId tenantId,
        Guid batchId,
        int rowNo,
        string raw,
        string? parsed,
        ImportRowStatus status)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowNo, 1);

        return new ImportRow
        {
            Id = id,
            TenantId = tenantId,
            BatchId = batchId,
            RowNo = rowNo,
            Raw = string.IsNullOrWhiteSpace(raw) ? "{}" : raw,
            Parsed = parsed,
            Status = status
        };
    }

    public void MarkCommitted(Guid entityId)
    {
        Status = ImportRowStatus.Committed;
        EntityId = entityId;
    }
}

/// <summary>A per-row, per-column message rendered at preview time (spec 01 §4.10).</summary>
public sealed class ImportRowError
{
    private ImportRowError()
    {
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid BatchId { get; private set; }

    public int RowNo { get; private set; }

    public string? ColumnKey { get; private set; }

    public ImportSeverity Severity { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string? Params { get; private set; }

    public string MessageAr { get; private set; } = string.Empty;

    public string MessageEn { get; private set; } = string.Empty;

    public static ImportRowError Create(
        Guid id,
        TenantId tenantId,
        Guid batchId,
        int rowNo,
        string? columnKey,
        ImportSeverity severity,
        string code,
        string? parameters,
        string messageAr,
        string messageEn) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
            BatchId = batchId,
            RowNo = rowNo,
            ColumnKey = columnKey,
            Severity = severity,
            Code = code,
            Params = parameters,
            MessageAr = messageAr,
            MessageEn = messageEn
        };
}

/// <summary>
/// Global registry of import types (spec 01 §4.10). No tenant column: the synchroniser upserts one row
/// per handler registered in DI; modules never insert here by hand.
/// </summary>
public sealed class ImportType
{
    private ImportType()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string OwnerModule { get; private set; } = string.Empty;

    public string NameAr { get; private set; } = string.Empty;

    public string NameEn { get; private set; } = string.Empty;

    public string PermissionCode { get; private set; } = string.Empty;

    public string Columns { get; private set; } = "[]";

    public bool SupportsSkipErrors { get; private set; }

    public int MaxRows { get; private set; }

    public bool RequiresSecondVerification { get; private set; }

    public Guid? TemplateFileId { get; private set; }

    public DateTimeOffset SyncedAt { get; private set; }

    public static ImportType Create(
        string code,
        string ownerModule,
        string nameAr,
        string nameEn,
        string permissionCode,
        string columns,
        bool supportsSkipErrors,
        int maxRows,
        bool requiresSecondVerification,
        DateTimeOffset now) =>
        new()
        {
            Code = code,
            OwnerModule = ownerModule,
            NameAr = nameAr,
            NameEn = nameEn,
            PermissionCode = permissionCode,
            Columns = columns,
            SupportsSkipErrors = supportsSkipErrors,
            MaxRows = maxRows,
            RequiresSecondVerification = requiresSecondVerification,
            SyncedAt = now
        };

    /// <summary>Idempotent upsert: a changed handler definition is rewritten, an unchanged one is not.</summary>
    public bool Sync(
        string ownerModule,
        string nameAr,
        string nameEn,
        string permissionCode,
        string columns,
        bool supportsSkipErrors,
        int maxRows,
        bool requiresSecondVerification,
        DateTimeOffset now)
    {
        var changed = !string.Equals(OwnerModule, ownerModule, StringComparison.Ordinal)
            || !string.Equals(NameAr, nameAr, StringComparison.Ordinal)
            || !string.Equals(NameEn, nameEn, StringComparison.Ordinal)
            || !string.Equals(PermissionCode, permissionCode, StringComparison.Ordinal)
            || !string.Equals(Columns, columns, StringComparison.Ordinal)
            || SupportsSkipErrors != supportsSkipErrors
            || MaxRows != maxRows
            || RequiresSecondVerification != requiresSecondVerification;

        if (!changed)
        {
            return false;
        }

        OwnerModule = ownerModule;
        NameAr = nameAr;
        NameEn = nameEn;
        PermissionCode = permissionCode;
        Columns = columns;
        SupportsSkipErrors = supportsSkipErrors;
        MaxRows = maxRows;
        RequiresSecondVerification = requiresSecondVerification;
        SyncedAt = now;
        return true;
    }
}
