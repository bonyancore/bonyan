using System.Data;
using Construction.Platform.Core.Application.Audit;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Audit;

public sealed record AuditBackfillSummary(
    int TenantsScanned,
    int TenantsBackfilled,
    int TenantsSkippedAlreadyValid,
    long RowsUpdated,
    bool DryRun);

/// <summary>
/// Option B C# single-source-of-truth backfill runner for <c>platform.audit_log</c> (PLT-109).
/// Executes strictly as the non-superuser, <c>NOBYPASSRLS</c> table owner (<c>cc_migrator</c>)
/// under <c>FORCE ROW LEVEL SECURITY</c> using the temporary Migration 1 owner policies.
/// Refuses execution if connected as a superuser (<c>postgres</c>), <c>BYPASSRLS</c>, <c>app</c>,
/// non-owner, or any role with bidirectional membership to <c>app</c>.
/// </summary>
public sealed class AuditChainBackfillRunner(ILogger<AuditChainBackfillRunner> logger)
{
    private readonly ILogger<AuditChainBackfillRunner> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<AuditBackfillSummary> RunAsync(
        string migratorConnectionString,
        bool dryRun = false,
        bool verifyExistingHashes = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(migratorConnectionString);

        NpgsqlConnection? discoveryConn = null;
        Exception? primaryException = null;
        var tenantIds = new List<Guid>();

        try
        {
            discoveryConn = new NpgsqlConnection(migratorConnectionString);
            await discoveryConn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await VerifySafeMigratorRoleAsync(discoveryConn, cancellationToken).ConfigureAwait(false);

            await using (var cmd = discoveryConn.CreateCommand())
            {
                cmd.CommandText = "SELECT id FROM platform.tenants ORDER BY id ASC;";
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    tenantIds.Add(reader.GetGuid(0));
                }
            }
        }
        catch (Exception ex)
        {
            primaryException = ex;
            throw;
        }
        finally
        {
            if (discoveryConn is not null)
            {
                try
                {
                    await discoveryConn.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception disposeEx) when (primaryException is not null)
                {
                    _logger.LogError(disposeEx, "Failed to dispose discovery connection after primary exception.");
                }
            }
        }

        var tenantsBackfilled = 0;
        var tenantsSkipped = 0;
        long totalRowsUpdated = 0;

        foreach (var tenantId in tenantIds)
        {
            var result = await BackfillTenantAsync(
                migratorConnectionString,
                tenantId,
                dryRun,
                verifyExistingHashes,
                cancellationToken).ConfigureAwait(false);

            if (result.Skipped)
            {
                tenantsSkipped++;
            }
            else
            {
                tenantsBackfilled++;
                totalRowsUpdated += result.RowsUpdated;
            }
        }

        return new AuditBackfillSummary(
            TenantsScanned: tenantIds.Count,
            TenantsBackfilled: tenantsBackfilled,
            TenantsSkippedAlreadyValid: tenantsSkipped,
            RowsUpdated: totalRowsUpdated,
            DryRun: dryRun);
    }

    private static async Task VerifySafeMigratorRoleAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT
                current_user,
                r.rolsuper,
                r.rolbypassrls,
                pg_get_userbyid(c.relowner) AS table_owner,
                c.relforcerowsecurity,
                pg_has_role('app', current_user, 'MEMBER') AS app_member_of_cur,
                pg_has_role(current_user, 'app', 'MEMBER') AS cur_member_of_app
            FROM pg_catalog.pg_roles r
            JOIN pg_catalog.pg_class c ON c.relname = 'audit_log'
            JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'platform'
            WHERE r.rolname = current_user;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Could not verify platform.audit_log ownership metadata.");
        }

        var activeRole = reader.GetString(0);
        var isSuper = reader.GetBoolean(1);
        var hasBypassRls = reader.GetBoolean(2);
        var tableOwner = reader.GetString(3);
        var forceRls = reader.GetBoolean(4);
        var appMemberOfCur = reader.GetBoolean(5);
        var curMemberOfApp = reader.GetBoolean(6);

        if (isSuper || hasBypassRls)
        {
            throw new InvalidOperationException(
                $"AuditChainBackfillRunner refuses to execute as role '{activeRole}' (rolsuper={isSuper}, rolbypassrls={hasBypassRls}). Use non-superuser NOBYPASSRLS role cc_migrator.");
        }

        if (string.Equals(activeRole, "app", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("AuditChainBackfillRunner cannot execute as runtime role 'app'.");
        }

        if (!string.Equals(activeRole, tableOwner, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"AuditChainBackfillRunner role '{activeRole}' is not the owner ('{tableOwner}') of platform.audit_log.");
        }

        if (!forceRls)
        {
            throw new InvalidOperationException("FORCE ROW LEVEL SECURITY must remain enabled on platform.audit_log.");
        }

        if (appMemberOfCur || curMemberOfApp)
        {
            throw new InvalidOperationException(
                $"Unsafe bidirectional role membership detected between 'app' and '{activeRole}'.");
        }
    }

    private async Task<(bool Skipped, long RowsUpdated)> BackfillTenantAsync(
        string connectionString,
        Guid tenantId,
        bool dryRun,
        bool verifyExistingHashes,
        CancellationToken ct)
    {
        NpgsqlConnection? connection = null;
        NpgsqlTransaction? transaction = null;
        Exception? primaryException = null;
        var commitAttempted = false;

        try
        {
            connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(ct).ConfigureAwait(false);
            transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

            // Set tenant RLS context locally & acquire per-tenant advisory lock.
            await using (var setupCmd = connection.CreateCommand())
            {
                setupCmd.Transaction = transaction;
                setupCmd.CommandText = """
                    SELECT set_config('app.tenant_id', @tenantId::text, true),
                           pg_advisory_xact_lock(hashtextextended('platform.audit_log:' || @tenantId::text, 0));
                    """;
                setupCmd.Parameters.AddWithValue("tenantId", tenantId);
                await setupCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            // Read all rows for this tenant in deterministic (at ASC, id ASC) order.
            var rows = new List<BackfillRow>();
            await using (var selectCmd = connection.CreateCommand())
            {
                selectCmd.Transaction = transaction;
                selectCmd.CommandText = """
                    SELECT id, tenant_id, at, user_id, entity_type, entity_id, action,
                           before::text, after::text, reason, ip_address, correlation_id,
                           module_code, project_id, actor_type, changed_fields, user_agent,
                           chain_seq, prev_hash, row_hash, hash_version
                    FROM platform.audit_log
                    WHERE tenant_id = @tenantId
                    ORDER BY at ASC, id ASC;
                    """;
                selectCmd.Parameters.AddWithValue("tenantId", tenantId);

                await using var reader = await selectCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    rows.Add(new BackfillRow(
                        Id: reader.GetGuid(0),
                        TenantId: reader.GetGuid(1),
                        At: reader.GetFieldValue<DateTimeOffset>(2),
                        UserId: reader.IsDBNull(3) ? null : reader.GetGuid(3),
                        EntityType: reader.GetString(4),
                        EntityId: reader.IsDBNull(5) ? null : reader.GetGuid(5),
                        Action: reader.GetString(6),
                        Before: reader.IsDBNull(7) ? null : reader.GetString(7),
                        After: reader.IsDBNull(8) ? null : reader.GetString(8),
                        Reason: reader.IsDBNull(9) ? null : reader.GetString(9),
                        IpAddress: reader.IsDBNull(10) ? null : reader.GetString(10),
                        CorrelationId: reader.IsDBNull(11) ? null : reader.GetGuid(11),
                        ModuleCode: reader.GetString(12),
                        ProjectId: reader.IsDBNull(13) ? null : reader.GetGuid(13),
                        ActorType: reader.GetString(14),
                        ChangedFields: reader.IsDBNull(15) ? null : reader.GetFieldValue<string[]>(15),
                        UserAgent: reader.IsDBNull(16) ? null : reader.GetString(16),
                        ChainSeq: reader.IsDBNull(17) ? null : reader.GetInt64(17),
                        PrevHash: reader.IsDBNull(18) ? null : reader.GetFieldValue<byte[]>(18),
                        RowHash: reader.IsDBNull(19) ? null : reader.GetFieldValue<byte[]>(19),
                        HashVersion: reader.GetInt16(20)));
                }
            }

            if (rows.Count == 0)
            {
                commitAttempted = true;
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                return (Skipped: true, RowsUpdated: 0);
            }

            // Full 5-invariant check before skipping any already-hashed tenant.
            var unhashedCount = rows.Count(r => r.RowHash is null || r.ChainSeq is null);
            var hashedCount = rows.Count - unhashedCount;

            if (unhashedCount == 0)
            {
                ValidateAllFiveInvariants(tenantId, rows, verifyExistingHashes);
                commitAttempted = true;
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                return (Skipped: true, RowsUpdated: 0);
            }

            if (hashedCount > 0)
            {
                // Mixed state (some hashed, some unhashed): fail closed rather than silently rewriting already-hashed rows.
                throw new InvalidOperationException(
                    $"Tenant '{tenantId}' has mixed hashed ({hashedCount}) and unhashed ({unhashedCount}) audit rows. Manual operator reconciliation required.");
            }

            if (dryRun)
            {
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation(
                        "DRY RUN: Tenant {TenantId} has {RowCount} unhashed audit row(s) eligible for backfill.",
                        tenantId,
                        rows.Count);
                }

                return (Skipped: false, RowsUpdated: rows.Count);
            }

            // Compute and persist deterministic per-tenant hash chain using C# AuditHashChain (single source of truth).
            byte[]? prevHash = null;
            long seq = 0;

            foreach (var row in rows)
            {
                seq++;
                var input = new AuditHashInput(
                    Id: row.Id,
                    TenantId: row.TenantId,
                    At: row.At,
                    UserId: row.UserId,
                    EntityType: row.EntityType,
                    EntityId: row.EntityId,
                    Action: row.Action,
                    Before: row.Before,
                    After: row.After,
                    Reason: row.Reason,
                    IpAddress: row.IpAddress,
                    CorrelationId: row.CorrelationId,
                    ModuleCode: row.ModuleCode,
                    ProjectId: row.ProjectId,
                    ActorType: row.ActorType,
                    ChangedFields: row.ChangedFields,
                    UserAgent: row.UserAgent,
                    ChainSeq: seq,
                    PrevHash: prevHash,
                    HashVersion: row.HashVersion);

                var rowHash = AuditHashChain.ComputeRowHash(input);

                await using var updateCmd = connection.CreateCommand();
                updateCmd.Transaction = transaction;
                updateCmd.CommandText = """
                    UPDATE platform.audit_log
                    SET chain_seq = @chainSeq,
                        prev_hash = @prevHash,
                        row_hash = @rowHash
                    WHERE id = @id AND tenant_id = @tenantId AND row_hash IS NULL;
                    """;
                updateCmd.Parameters.AddWithValue("chainSeq", seq);
                updateCmd.Parameters.Add(new NpgsqlParameter("prevHash", NpgsqlDbType.Bytea)
                {
                    Value = (object?)prevHash ?? DBNull.Value
                });
                updateCmd.Parameters.Add(new NpgsqlParameter("rowHash", NpgsqlDbType.Bytea)
                {
                    Value = rowHash
                });
                updateCmd.Parameters.AddWithValue("id", row.Id);
                updateCmd.Parameters.AddWithValue("tenantId", tenantId);

                var affected = await updateCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        $"Expected to backfill exactly 1 row for audit_log id '{row.Id}', but updated {affected}.");
                }

                prevHash = rowHash;
            }

            commitAttempted = true;
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Backfilled {RowCount} audit_log rows for tenant {TenantId} into hash_version={Version} chain.",
                    rows.Count,
                    tenantId,
                    AuditHashChain.CurrentVersion);
            }

            return (Skipped: false, RowsUpdated: rows.Count);
        }
        catch (Exception ex)
        {
            primaryException = ex;
            throw;
        }
        finally
        {
            List<Exception>? cleanupFailures = null;
            if (transaction is not null)
            {
                if (!commitAttempted)
                {
                    try { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception ex) { (cleanupFailures ??= []).Add(ex); }
                }

                try { await transaction.DisposeAsync().ConfigureAwait(false); }
                catch (Exception ex) { (cleanupFailures ??= []).Add(ex); }
            }

            if (connection is not null)
            {
                try { await connection.DisposeAsync().ConfigureAwait(false); }
                catch (Exception ex) { (cleanupFailures ??= []).Add(ex); }
            }

            if (cleanupFailures is not null)
            {
                foreach (var failure in cleanupFailures)
                {
                    _logger.LogError(failure, "Backfill cleanup failed for tenant {TenantId} (primaryException={HasPrimary}).", tenantId, primaryException is not null);
                }
            }
        }
    }

    private static void ValidateAllFiveInvariants(Guid tenantId, List<BackfillRow> rows, bool verifyHashes)
    {
        var ordered = rows.OrderBy(r => r.ChainSeq!.Value).ToList();
        byte[]? expectedPrev = null;

        for (var i = 0; i < ordered.Count; i++)
        {
            var expectedSeq = i + 1L;
            var row = ordered[i];

            if (row.ChainSeq != expectedSeq)
            {
                throw new InvalidOperationException(
                    $"Tenant '{tenantId}' chain_seq gap/duplicate: expected {expectedSeq}, found {row.ChainSeq}.");
            }

            if (expectedSeq == 1 && row.PrevHash is not null)
            {
                throw new InvalidOperationException($"Tenant '{tenantId}' Genesis row has non-null prev_hash.");
            }

            if (expectedSeq > 1 && (row.PrevHash is null || !row.PrevHash.AsSpan().SequenceEqual(expectedPrev)))
            {
                throw new InvalidOperationException(
                    $"Tenant '{tenantId}' broken prev_hash link at chain_seq {expectedSeq} (id={row.Id}).");
            }

            if (verifyHashes)
            {
                var recomputed = AuditHashChain.ComputeRowHash(new AuditHashInput(
                    row.Id, row.TenantId, row.At, row.UserId, row.EntityType, row.EntityId, row.Action,
                    row.Before, row.After, row.Reason, row.IpAddress, row.CorrelationId,
                    row.ModuleCode, row.ProjectId, row.ActorType, row.ChangedFields, row.UserAgent,
                    row.ChainSeq!.Value, row.PrevHash, row.HashVersion));

                if (!recomputed.AsSpan().SequenceEqual(row.RowHash))
                {
                    throw new InvalidOperationException(
                        $"Tenant '{tenantId}' hash mismatch at chain_seq {expectedSeq} (id={row.Id}).");
                }
            }

            expectedPrev = row.RowHash;
        }
    }

    private sealed record BackfillRow(
        Guid Id,
        Guid TenantId,
        DateTimeOffset At,
        Guid? UserId,
        string EntityType,
        Guid? EntityId,
        string Action,
        string? Before,
        string? After,
        string? Reason,
        string? IpAddress,
        Guid? CorrelationId,
        string ModuleCode,
        Guid? ProjectId,
        string ActorType,
        string[]? ChangedFields,
        string? UserAgent,
        long? ChainSeq,
        byte[]? PrevHash,
        byte[]? RowHash,
        short HashVersion);
}

