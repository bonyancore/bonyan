using System.Data.Common;
using Construction.Platform.Contracts;
using Npgsql;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Reads a file's state from <c>platform.files</c> inside the caller's open transaction.
///
/// <para>
/// The query is tenant-scoped by <c>tenant_id</c>, so a file belonging to another tenant is
/// indistinguishable from a file that does not exist: both return <c>null</c> and the caller
/// must reject. This is deliberate, because reporting "exists but not yours" would leak the
/// presence of another tenant's data.
/// </para>
/// </summary>
internal sealed class FileEvidenceGateway : IFileEvidenceGateway
{
    public async Task<FileEvidenceState?> GetStateAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid fileId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (fileId == Guid.Empty) return null;

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT f.id, f.status, f.scan_status
            FROM platform.files f
            WHERE f.id = @id
              AND f.tenant_id = current_setting('app.tenant_id')::uuid
              AND f.deleted_at IS NULL;
            """;
        command.Parameters.Add(new NpgsqlParameter("id", fileId));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

        return new FileEvidenceState(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.IsDBNull(2) ? string.Empty : reader.GetString(2));
    }
}
