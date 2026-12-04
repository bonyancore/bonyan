using System.Data.Common;
using System.Diagnostics;
using Construction.Kernel;
using Construction.Kernel.Audit;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Core.Application.Audit;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Audit;

/// <summary>
/// Writes hash-chained rows to the append-only <c>platform.audit_log</c> on the caller's active
/// <c>READ COMMITTED</c> transaction (Spec 01 §4.6, §6.4 BR-PLT-33, BR-PLT-34).
/// </summary>
public sealed class PostgresAuditLog : IAuditLog, IAuditWriter, IAuditTrailWriter
{
    private readonly AuditOptions _options;
    private readonly IClock _clock;

    public PostgresAuditLog(
        IOptions<AuditOptions>? options = null,
        IClock? clock = null)
    {
        _options = options?.Value ?? new AuditOptions();
        _clock = clock ?? new SystemClock(TimeProvider.System);
    }

    public Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return WriteCoreAsync(connection, transaction, entry, cancellationToken);
    }

    public Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var entry = new AuditEntry(
            TenantId: request.TenantId,
            UserId: request.UserId,
            EntityType: request.EntityType,
            EntityId: request.EntityId,
            Action: request.Action,
            Before: request.Before,
            After: request.After,
            Reason: request.Reason,
            IpAddress: request.IpAddress,
            CorrelationId: request.CorrelationId,
            ModuleCode: request.ModuleCode,
            ProjectId: request.ProjectId,
            ActorType: request.ActorType,
            ChangedFields: request.ChangedFields,
            UserAgent: request.UserAgent);
        return WriteCoreAsync(connection, transaction, entry, cancellationToken);
    }

    public Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditTrailRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        var entry = new AuditEntry(
            TenantId: record.TenantId,
            UserId: record.UserId,
            EntityType: record.EntityType,
            EntityId: record.EntityId,
            Action: record.Action,
            Before: record.Before,
            After: record.After,
            Reason: record.Reason,
            IpAddress: record.IpAddress,
            CorrelationId: record.CorrelationId,
            ModuleCode: record.ModuleCode,
            ProjectId: record.ProjectId,
            ActorType: record.ActorType,
            ChangedFields: record.ChangedFields,
            UserAgent: record.UserAgent);
        return WriteCoreAsync(connection, transaction, entry, cancellationToken);
    }

    private async Task WriteCoreAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditEntry entry,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        if (entry.TenantId == Guid.Empty)
        {
            throw new ArgumentException("Audit entry TenantId must not be Guid.Empty.", nameof(entry));
        }

        if (string.IsNullOrWhiteSpace(entry.EntityType))
        {
            throw new ArgumentException("Audit entry EntityType is required.", nameof(entry));
        }

        if (string.IsNullOrWhiteSpace(entry.Action))
        {
            throw new ArgumentException("Audit entry Action is required.", nameof(entry));
        }

        await AcquirePerTenantChainLockAsync(connection, transaction, entry.TenantId, cancellationToken)
            .ConfigureAwait(false);

        var (prevSeq, prevHash) = await ReadChainHeadAsync(connection, transaction, entry.TenantId, cancellationToken)
            .ConfigureAwait(false);

        var id = Guid.CreateVersion7();
        var at = AuditHashChain.TruncateToMicrosecondsUtc(_clock.UtcNow);
        var chainSeq = prevSeq + 1L;
        var moduleCode = string.IsNullOrWhiteSpace(entry.ModuleCode) ? "platform" : entry.ModuleCode.Trim();
        var actorType = string.IsNullOrWhiteSpace(entry.ActorType) ? "user" : entry.ActorType.Trim();
        var maskedBefore = AuditFieldMasker.MaskJson(entry.Before);
        var maskedAfter = AuditFieldMasker.MaskJson(entry.After);
        var changedFields = entry.ChangedFields is null
            ? null
            : entry.ChangedFields.OrderBy(f => f, StringComparer.Ordinal).ToArray();

        var hashInput = new AuditHashInput(
            Id: id,
            TenantId: entry.TenantId,
            At: at,
            UserId: entry.UserId,
            EntityType: entry.EntityType,
            EntityId: entry.EntityId,
            Action: entry.Action,
            Before: maskedBefore,
            After: maskedAfter,
            Reason: entry.Reason,
            IpAddress: entry.IpAddress,
            CorrelationId: entry.CorrelationId,
            ModuleCode: moduleCode,
            ProjectId: entry.ProjectId,
            ActorType: actorType,
            ChangedFields: changedFields,
            UserAgent: entry.UserAgent,
            ChainSeq: chainSeq,
            PrevHash: prevHash,
            HashVersion: AuditHashChain.CurrentVersion);

        var rowHash = AuditHashChain.ComputeRowHash(hashInput);

        await using var insertCmd = connection.CreateCommand();
        insertCmd.Transaction = transaction;
        insertCmd.CommandText = """
            INSERT INTO platform.audit_log
                (id, tenant_id, at, user_id, entity_type, entity_id, action,
                 before, after, reason, ip_address, correlation_id,
                 module_code, project_id, actor_type, changed_fields, user_agent,
                 chain_seq, prev_hash, row_hash, hash_version)
            VALUES
                (@id, @tenantId, @at, @userId, @entityType, @entityId, @action,
                 @before, @after, @reason, @ip, @correlationId,
                 @moduleCode, @projectId, @actorType, @changedFields, @userAgent,
                 @chainSeq, @prevHash, @rowHash, @hashVersion);
            """;

        insertCmd.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
        insertCmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = entry.TenantId });
        insertCmd.Parameters.Add(new NpgsqlParameter("at", NpgsqlDbType.TimestampTz) { Value = at });
        insertCmd.Parameters.Add(new NpgsqlParameter("userId", NpgsqlDbType.Uuid) { Value = (object?)entry.UserId ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("entityType", NpgsqlDbType.Text) { Value = entry.EntityType });
        insertCmd.Parameters.Add(new NpgsqlParameter("entityId", NpgsqlDbType.Uuid) { Value = (object?)entry.EntityId ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("action", NpgsqlDbType.Text) { Value = entry.Action });
        insertCmd.Parameters.Add(new NpgsqlParameter("before", NpgsqlDbType.Jsonb) { Value = (object?)maskedBefore ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("after", NpgsqlDbType.Jsonb) { Value = (object?)maskedAfter ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("reason", NpgsqlDbType.Text) { Value = (object?)entry.Reason ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("ip", NpgsqlDbType.Text) { Value = (object?)entry.IpAddress ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("correlationId", NpgsqlDbType.Uuid) { Value = (object?)entry.CorrelationId ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("moduleCode", NpgsqlDbType.Text) { Value = moduleCode });
        insertCmd.Parameters.Add(new NpgsqlParameter("projectId", NpgsqlDbType.Uuid) { Value = (object?)entry.ProjectId ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("actorType", NpgsqlDbType.Text) { Value = actorType });
        insertCmd.Parameters.Add(new NpgsqlParameter("changedFields", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = (object?)changedFields ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("userAgent", NpgsqlDbType.Text) { Value = (object?)entry.UserAgent ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("chainSeq", NpgsqlDbType.Bigint) { Value = chainSeq });
        insertCmd.Parameters.Add(new NpgsqlParameter("prevHash", NpgsqlDbType.Bytea) { Value = (object?)prevHash ?? DBNull.Value });
        insertCmd.Parameters.Add(new NpgsqlParameter("rowHash", NpgsqlDbType.Bytea) { Value = rowHash });
        insertCmd.Parameters.Add(new NpgsqlParameter("hashVersion", NpgsqlDbType.Smallint) { Value = AuditHashChain.CurrentVersion });

        await insertCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task AcquirePerTenantChainLockAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var budget = _options.LockAcquireBudget > TimeSpan.Zero
            ? _options.LockAcquireBudget
            : TimeSpan.FromMilliseconds(250);
        var delayMs = Math.Max(1.0, _options.InitialRetryDelay.TotalMilliseconds);
        var maxDelayMs = Math.Max(delayMs, _options.MaxRetryDelay.TotalMilliseconds);

        var startTimestamp = Stopwatch.GetTimestamp();
        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budgetCts.CancelAfter(budget);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var elapsed = Stopwatch.GetElapsedTime(startTimestamp);
            var remaining = budget - elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new AuditLockContentionException(tenantId, budget);
            }

            int result;
            try
            {
                await using var lockCmd = connection.CreateCommand();
                lockCmd.Transaction = transaction;
                lockCmd.CommandTimeout = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
                lockCmd.CommandText = """
                    SELECT CASE
                        WHEN current_setting('transaction_isolation') <> 'read committed' THEN -1
                        WHEN pg_try_advisory_xact_lock(hashtextextended('platform.audit_log:' || @tenantId::text, 0)) THEN 1
                        ELSE 0
                    END;
                    """;
                lockCmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });

                var scalar = await lockCmd.ExecuteScalarAsync(budgetCts.Token).ConfigureAwait(false);
                result = Convert.ToInt32(scalar, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AuditLockContentionException(tenantId, budget);
            }
            catch (PostgresException ex) when (ex.SqlState == "57014" && !cancellationToken.IsCancellationRequested)
            {
                // PostgreSQL query_canceled (57014) raised when our linked budget token cancels the command.
                throw new AuditLockContentionException(tenantId, budget, ex);
            }

            if (result == -1)
            {
                throw new InvalidOperationException(
                    "Audit log writes require a READ COMMITTED transaction so the chain head is visible under the per-tenant advisory lock.");
            }

            if (result == 1)
            {
                return;
            }

            elapsed = Stopwatch.GetElapsedTime(startTimestamp);
            remaining = budget - elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new AuditLockContentionException(tenantId, budget);
            }

            var jitteredMs = delayMs * (0.5 + Random.Shared.NextDouble() * 0.5);
            var sleepDuration = TimeSpan.FromMilliseconds(Math.Min(jitteredMs, remaining.TotalMilliseconds));
            if (sleepDuration > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(sleepDuration, budgetCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new AuditLockContentionException(tenantId, budget);
                }
            }

            delayMs = Math.Min(delayMs * 2.0, maxDelayMs);
        }
    }

    private static async Task<(long ChainSeq, byte[]? RowHash)> ReadChainHeadAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var headCmd = connection.CreateCommand();
        headCmd.Transaction = transaction;
        headCmd.CommandText = """
            SELECT chain_seq, row_hash
            FROM platform.audit_log
            WHERE tenant_id = @tenantId
            ORDER BY chain_seq DESC
            LIMIT 1;
            """;
        headCmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });

        await using var reader = await headCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var seq = reader.GetInt64(0);
            var hash = (byte[])reader.GetValue(1);
            return (seq, hash);
        }

        return (0L, null);
    }
}
