using System.Data.Common;

namespace Construction.Platform.Contracts;

/// <summary>
/// Read-only check that a file exists in the active tenant and is usable as evidence.
///
/// <para>
/// Modules that store a file reference (for example a party bank account's supporting document)
/// must not trust the identifier the caller supplied. This port lets them confirm, inside their own
/// transaction, that the file is real and has passed scanning before the reference is persisted.
/// </para>
/// </summary>
public interface IFileEvidenceGateway
{
    /// <summary>
    /// Returns the file's state for the active tenant, or <c>null</c> when the file does not exist
    /// in that tenant. Callers must treat <c>null</c> as a rejection, never as "unknown, allow".
    /// </summary>
    Task<FileEvidenceState?> GetStateAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid fileId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Minimal file state needed to decide whether a file may be used as evidence.
/// </summary>
public sealed record FileEvidenceState(Guid FileId, string Status, string ScanStatus)
{
    /// <summary>
    /// A file is usable as evidence only when it is fully stored and has passed scanning.
    /// A quarantined, deleted, pending or still-scanning file is never acceptable.
    /// </summary>
    public bool IsUsableAsEvidence =>
        string.Equals(Status, "available", StringComparison.Ordinal) &&
        string.Equals(ScanStatus, "clean", StringComparison.Ordinal);
}
