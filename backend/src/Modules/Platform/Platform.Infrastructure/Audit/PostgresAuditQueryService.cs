using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Core.Application.Audit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Audit;

/// <summary>
/// Read-only query and cryptographic hash-chain verification service for <c>platform.audit_log</c>
/// (Spec 01 §6.4 BR-PLT-33, §7.5).
/// </summary>
public sealed class PostgresAuditQueryService : IAuditQueryService
{
    private readonly Func<CancellationToken, Task<DbConnection>> _connectionFactory;
    private readonly AuditOptions _options;

    public PostgresAuditQueryService(
        IConfiguration configuration,
        IOptions<AuditOptions>? options = null)
        : this(CreateConnectionFactory(configuration), options)
    {
    }

    public PostgresAuditQueryService(
        Func<CancellationToken, Task<DbConnection>> connectionFactory,
        IOptions<AuditOptions>? options = null)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
        _options = options?.Value ?? new AuditOptions();
    }

    private static Func<CancellationToken, Task<DbConnection>> CreateConnectionFactory(IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        return _ => Task.FromResult<DbConnection>(new NpgsqlConnection(connStr));
    }

    public async Task<AuditSearchPageDto> SearchAsync(
        Guid tenantId,
        AuditSearchFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("tenantId must not be empty.", nameof(tenantId));
        }

        var limit = Math.Clamp(filter.Limit, 1, 100);
        return await ExecuteReadOnlyAsync(tenantId, async (conn, tx, ct) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                SELECT id, chain_seq, at, user_id, actor_type, module_code, entity_type, entity_id,
                       project_id, action, changed_fields, before::text, after::text, reason,
                       ip_address, user_agent, correlation_id, hash_version
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND (@userId IS NULL OR user_id = @userId)
                  AND (@entityType IS NULL OR entity_type = @entityType)
                  AND (@entityId IS NULL OR entity_id = @entityId)
                  AND (@action IS NULL OR action = @action)
                  AND (@projectId IS NULL OR project_id = @projectId)
                  AND (@fromAt IS NULL OR at >= @fromAt)
                  AND (@toAt IS NULL OR at <= @toAt)
                  AND (@cursorAt IS NULL OR (at, id) < (@cursorAt, @cursorId))
                ORDER BY at DESC, id DESC
                LIMIT @pageLimit;
                """;

            cmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
            cmd.Parameters.Add(new NpgsqlParameter("userId", NpgsqlDbType.Uuid) { Value = (object?)filter.UserId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("entityType", NpgsqlDbType.Text) { Value = (object?)NullIfWhiteSpace(filter.EntityType) ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("entityId", NpgsqlDbType.Uuid) { Value = (object?)filter.EntityId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("action", NpgsqlDbType.Text) { Value = (object?)NullIfWhiteSpace(filter.Action) ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("projectId", NpgsqlDbType.Uuid) { Value = (object?)filter.ProjectId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("fromAt", NpgsqlDbType.TimestampTz) { Value = (object?)filter.From ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("toAt", NpgsqlDbType.TimestampTz) { Value = (object?)filter.To ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("cursorAt", NpgsqlDbType.TimestampTz) { Value = (object?)filter.CursorAt ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("cursorId", NpgsqlDbType.Uuid) { Value = (object?)filter.CursorId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("pageLimit", NpgsqlDbType.Integer) { Value = limit + 1 });

            var rows = await ReadItemsAsync(cmd, ct).ConfigureAwait(false);
            return BuildPage(rows, limit);
        }, IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AuditSearchPageDto> GetRecordHistoryAsync(
        Guid tenantId,
        string entityType,
        Guid entityId,
        DateTimeOffset? cursorAt,
        Guid? cursorId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("tenantId must not be empty.", nameof(tenantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        var clampedLimit = Math.Clamp(limit, 1, 100);

        return await ExecuteReadOnlyAsync(tenantId, async (conn, tx, ct) =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                SELECT id, chain_seq, at, user_id, actor_type, module_code, entity_type, entity_id,
                       project_id, action, changed_fields, before::text, after::text, reason,
                       ip_address, user_agent, correlation_id, hash_version
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND entity_type = @entityType
                  AND entity_id = @entityId
                  AND (@cursorAt IS NULL OR (at, id) < (@cursorAt, @cursorId))
                ORDER BY at DESC, id DESC
                LIMIT @pageLimit;
                """;

            cmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
            cmd.Parameters.Add(new NpgsqlParameter("entityType", NpgsqlDbType.Text) { Value = entityType.Trim() });
            cmd.Parameters.Add(new NpgsqlParameter("entityId", NpgsqlDbType.Uuid) { Value = entityId });
            cmd.Parameters.Add(new NpgsqlParameter("cursorAt", NpgsqlDbType.TimestampTz) { Value = (object?)cursorAt ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("cursorId", NpgsqlDbType.Uuid) { Value = (object?)cursorId ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("pageLimit", NpgsqlDbType.Integer) { Value = clampedLimit + 1 });

            var rows = await ReadItemsAsync(cmd, ct).ConfigureAwait(false);
            return BuildPage(rows, clampedLimit);
        }, IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AuditChainVerifyResultDto> VerifyChainAsync(
        Guid tenantId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("tenantId must not be empty.", nameof(tenantId));
        }

        var isBounded = from.HasValue || to.HasValue;
        var batchSize = Math.Max(1, _options.VerifyBatchSize);

        return await ExecuteReadOnlyAsync(tenantId, async (conn, tx, ct) =>
        {
            if (!isBounded)
            {
                return await VerifyFullChainCoreAsync(conn, tx, tenantId, batchSize, ct).ConfigureAwait(false);
            }

            return await VerifyBoundedRangeCoreAsync(conn, tx, tenantId, from, to, batchSize, ct).ConfigureAwait(false);
        }, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<AuditChainVerifyResultDto> VerifyFullChainCoreAsync(
        DbConnection conn,
        DbTransaction tx,
        Guid tenantId,
        int batchSize,
        CancellationToken ct)
    {
        long afterSeq = 0;
        long? rangeStartSeq = null;
        long? rangeEndSeq = null;
        var checkedCount = 0;
        long expectedSeq = 1;
        byte[]? expectedPrevHash = null;

        while (true)
        {
            var batch = await ReadVerifyBatchAsync(conn, tx, tenantId, afterSeq, maxSeq: null, batchSize, ct)
                .ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var row in batch)
            {
                rangeStartSeq ??= row.ChainSeq;
                rangeEndSeq = row.ChainSeq;
                checkedCount++;

                if (row.ChainSeq != expectedSeq)
                {
                    return new AuditChainVerifyResultDto(
                        Ok: false,
                        VerificationScope: "full_chain",
                        RangeStartSeq: rangeStartSeq,
                        RangeEndSeq: rangeEndSeq,
                        CheckedCount: checkedCount,
                        LeadingBoundaryVerified: expectedSeq > 1,
                        TrailingBoundaryVerified: false,
                        FirstBrokenId: row.Id,
                        FailureReason: expectedSeq == 1
                            ? $"genesis_seq_mismatch: expected 1, got {row.ChainSeq}"
                            : $"chain_seq_gap: expected {expectedSeq}, got {row.ChainSeq}");
                }

                if (!BytesEqual(row.PrevHash, expectedPrevHash))
                {
                    return new AuditChainVerifyResultDto(
                        Ok: false,
                        VerificationScope: "full_chain",
                        RangeStartSeq: rangeStartSeq,
                        RangeEndSeq: rangeEndSeq,
                        CheckedCount: checkedCount,
                        LeadingBoundaryVerified: expectedSeq > 1,
                        TrailingBoundaryVerified: false,
                        FirstBrokenId: row.Id,
                        FailureReason: expectedSeq == 1
                            ? "genesis_prev_hash_not_null"
                            : "prev_hash_mismatch");
                }

                if (!VerifyRowHash(row, out var hashError))
                {
                    return new AuditChainVerifyResultDto(
                        Ok: false,
                        VerificationScope: "full_chain",
                        RangeStartSeq: rangeStartSeq,
                        RangeEndSeq: rangeEndSeq,
                        CheckedCount: checkedCount,
                        LeadingBoundaryVerified: expectedSeq > 1,
                        TrailingBoundaryVerified: false,
                        FirstBrokenId: row.Id,
                        FailureReason: hashError);
                }

                expectedPrevHash = row.RowHash;
                expectedSeq++;
                afterSeq = row.ChainSeq;
            }
        }

        return new AuditChainVerifyResultDto(
            Ok: true,
            VerificationScope: "full_chain",
            RangeStartSeq: rangeStartSeq,
            RangeEndSeq: rangeEndSeq,
            CheckedCount: checkedCount,
            LeadingBoundaryVerified: true,
            TrailingBoundaryVerified: true,
            FirstBrokenId: null,
            FailureReason: null);
    }

    private static async Task<AuditChainVerifyResultDto> VerifyBoundedRangeCoreAsync(
        DbConnection conn,
        DbTransaction tx,
        Guid tenantId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int batchSize,
        CancellationToken ct)
    {
        // Locate [minSeq, maxSeq] within the requested time window.
        long? minSeq;
        long? maxSeq;
        await using (var boundsCmd = conn.CreateCommand())
        {
            boundsCmd.Transaction = tx;
            boundsCmd.CommandText = """
                SELECT MIN(chain_seq), MAX(chain_seq)
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND (@fromAt IS NULL OR at >= @fromAt)
                  AND (@toAt IS NULL OR at <= @toAt);
                """;
            boundsCmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
            boundsCmd.Parameters.Add(new NpgsqlParameter("fromAt", NpgsqlDbType.TimestampTz) { Value = (object?)from ?? DBNull.Value });
            boundsCmd.Parameters.Add(new NpgsqlParameter("toAt", NpgsqlDbType.TimestampTz) { Value = (object?)to ?? DBNull.Value });

            await using var reader = await boundsCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            await reader.ReadAsync(ct).ConfigureAwait(false);
            minSeq = reader.IsDBNull(0) ? null : reader.GetInt64(0);
            maxSeq = reader.IsDBNull(1) ? null : reader.GetInt64(1);
        }

        if (!minSeq.HasValue || !maxSeq.HasValue)
        {
            return new AuditChainVerifyResultDto(
                Ok: true,
                VerificationScope: "bounded_range",
                RangeStartSeq: null,
                RangeEndSeq: null,
                CheckedCount: 0,
                LeadingBoundaryVerified: false,
                TrailingBoundaryVerified: false,
                FirstBrokenId: null,
                FailureReason: null);
        }

        var rangeStartSeq = minSeq.Value;
        var rangeEndSeq = maxSeq.Value;
        byte[]? expectedPrevHash = null;
        var leadingBoundaryVerified = false;

        // 1. Verify leading boundary (chain_seq = minSeq - 1, or Genesis when minSeq == 1).
        if (rangeStartSeq == 1)
        {
            leadingBoundaryVerified = true;
            expectedPrevHash = null;
        }
        else
        {
            var prevRow = await ReadRowBySeqAsync(conn, tx, tenantId, rangeStartSeq - 1, ct).ConfigureAwait(false);
            if (prevRow is null)
            {
                var firstInRange = await ReadRowBySeqAsync(conn, tx, tenantId, rangeStartSeq, ct).ConfigureAwait(false);
                return new AuditChainVerifyResultDto(
                    Ok: false,
                    VerificationScope: "bounded_range",
                    RangeStartSeq: rangeStartSeq,
                    RangeEndSeq: rangeEndSeq,
                    CheckedCount: 0,
                    LeadingBoundaryVerified: false,
                    TrailingBoundaryVerified: false,
                    FirstBrokenId: firstInRange?.Id,
                    FailureReason: "leading_boundary_missing");
            }

            if (!VerifyRowHash(prevRow, out var prevHashError))
            {
                return new AuditChainVerifyResultDto(
                    Ok: false,
                    VerificationScope: "bounded_range",
                    RangeStartSeq: rangeStartSeq,
                    RangeEndSeq: rangeEndSeq,
                    CheckedCount: 0,
                    LeadingBoundaryVerified: false,
                    TrailingBoundaryVerified: false,
                    FirstBrokenId: prevRow.Id,
                    FailureReason: $"leading_boundary_{prevHashError}");
            }

            expectedPrevHash = prevRow.RowHash;
            leadingBoundaryVerified = true;
        }

        // 2. Stream and verify every contiguous row in [rangeStartSeq, rangeEndSeq].
        long afterSeq = rangeStartSeq - 1;
        long expectedSeq = rangeStartSeq;
        var checkedCount = 0;
        byte[]? lastRowHash = null;

        while (afterSeq < rangeEndSeq)
        {
            var batch = await ReadVerifyBatchAsync(conn, tx, tenantId, afterSeq, rangeEndSeq, batchSize, ct)
                .ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var row in batch)
            {
                checkedCount++;

                if (row.ChainSeq != expectedSeq)
                {
                    return new AuditChainVerifyResultDto(
                        Ok: false,
                        VerificationScope: "bounded_range",
                        RangeStartSeq: rangeStartSeq,
                        RangeEndSeq: row.ChainSeq,
                        CheckedCount: checkedCount,
                        LeadingBoundaryVerified: leadingBoundaryVerified,
                        TrailingBoundaryVerified: false,
                        FirstBrokenId: row.Id,
                        FailureReason: $"chain_seq_gap: expected {expectedSeq}, got {row.ChainSeq}");
                }

                if (!BytesEqual(row.PrevHash, expectedPrevHash))
                {
                    return new AuditChainVerifyResultDto(
                        Ok: false,
                        VerificationScope: "bounded_range",
                        RangeStartSeq: rangeStartSeq,
                        RangeEndSeq: row.ChainSeq,
                        CheckedCount: checkedCount,
                        LeadingBoundaryVerified: leadingBoundaryVerified,
                        TrailingBoundaryVerified: false,
                        FirstBrokenId: row.Id,
                        FailureReason: row.ChainSeq == 1
                            ? "genesis_prev_hash_not_null"
                            : "prev_hash_mismatch");
                }

                if (!VerifyRowHash(row, out var hashError))
                {
                    return new AuditChainVerifyResultDto(
                        Ok: false,
                        VerificationScope: "bounded_range",
                        RangeStartSeq: rangeStartSeq,
                        RangeEndSeq: row.ChainSeq,
                        CheckedCount: checkedCount,
                        LeadingBoundaryVerified: leadingBoundaryVerified,
                        TrailingBoundaryVerified: false,
                        FirstBrokenId: row.Id,
                        FailureReason: hashError);
                }

                expectedPrevHash = row.RowHash;
                lastRowHash = row.RowHash;
                expectedSeq++;
                afterSeq = row.ChainSeq;
            }
        }

        // 3. Verify trailing boundary (first row with chain_seq > rangeEndSeq, if any).
        var nextRows = await ReadVerifyBatchAsync(conn, tx, tenantId, rangeEndSeq, maxSeq: null, batchSize: 1, ct)
            .ConfigureAwait(false);
        if (nextRows.Count > 0)
        {
            var nextRow = nextRows[0];
            if (nextRow.ChainSeq != rangeEndSeq + 1)
            {
                return new AuditChainVerifyResultDto(
                    Ok: false,
                    VerificationScope: "bounded_range",
                    RangeStartSeq: rangeStartSeq,
                    RangeEndSeq: rangeEndSeq,
                    CheckedCount: checkedCount,
                    LeadingBoundaryVerified: leadingBoundaryVerified,
                    TrailingBoundaryVerified: false,
                    FirstBrokenId: nextRow.Id,
                    FailureReason: $"trailing_boundary_gap: expected {rangeEndSeq + 1}, got {nextRow.ChainSeq}");
            }

            if (!BytesEqual(nextRow.PrevHash, lastRowHash))
            {
                return new AuditChainVerifyResultDto(
                    Ok: false,
                    VerificationScope: "bounded_range",
                    RangeStartSeq: rangeStartSeq,
                    RangeEndSeq: rangeEndSeq,
                    CheckedCount: checkedCount,
                    LeadingBoundaryVerified: leadingBoundaryVerified,
                    TrailingBoundaryVerified: false,
                    FirstBrokenId: nextRow.Id,
                    FailureReason: "trailing_boundary_prev_hash_mismatch");
            }

            if (!VerifyRowHash(nextRow, out var nextHashError))
            {
                return new AuditChainVerifyResultDto(
                    Ok: false,
                    VerificationScope: "bounded_range",
                    RangeStartSeq: rangeStartSeq,
                    RangeEndSeq: rangeEndSeq,
                    CheckedCount: checkedCount,
                    LeadingBoundaryVerified: leadingBoundaryVerified,
                    TrailingBoundaryVerified: false,
                    FirstBrokenId: nextRow.Id,
                    FailureReason: $"trailing_boundary_{nextHashError}");
            }
        }

        return new AuditChainVerifyResultDto(
            Ok: true,
            VerificationScope: "bounded_range",
            RangeStartSeq: rangeStartSeq,
            RangeEndSeq: rangeEndSeq,
            CheckedCount: checkedCount,
            LeadingBoundaryVerified: leadingBoundaryVerified,
            TrailingBoundaryVerified: true,
            FirstBrokenId: null,
            FailureReason: null);
    }

    private static bool VerifyRowHash(VerifyRow row, out string? error)
    {
        if (row.HashVersion != AuditHashChain.CurrentVersion)
        {
            error = $"unsupported_hash_version:{row.HashVersion}";
            return false;
        }

        var computed = AuditHashChain.ComputeRowHash(new AuditHashInput(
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
            ChainSeq: row.ChainSeq,
            PrevHash: row.PrevHash,
            HashVersion: row.HashVersion));

        if (!BytesEqual(computed, row.RowHash))
        {
            error = "row_hash_mismatch";
            return false;
        }

        error = null;
        return true;
    }

    private static bool BytesEqual(byte[]? a, byte[]? b)
    {
        if (a is null && b is null)
        {
            return true;
        }

        if (a is null || b is null || a.Length != b.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static async Task<VerifyRow?> ReadRowBySeqAsync(
        DbConnection conn,
        DbTransaction tx,
        Guid tenantId,
        long chainSeq,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, tenant_id, at, user_id, entity_type, entity_id, action,
                   before::text, after::text, reason, ip_address, correlation_id,
                   module_code, project_id, actor_type, changed_fields, user_agent,
                   chain_seq, prev_hash, row_hash, hash_version
            FROM platform.audit_log
            WHERE tenant_id = @tenantId
              AND chain_seq = @chainSeq
            LIMIT 1;
            """;
        cmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
        cmd.Parameters.Add(new NpgsqlParameter("chainSeq", NpgsqlDbType.Bigint) { Value = chainSeq });

        var list = await ReadVerifyRowsAsync(cmd, ct).ConfigureAwait(false);
        return list.Count > 0 ? list[0] : null;
    }

    private static async Task<List<VerifyRow>> ReadVerifyBatchAsync(
        DbConnection conn,
        DbTransaction tx,
        Guid tenantId,
        long afterSeq,
        long? maxSeq,
        int batchSize,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT id, tenant_id, at, user_id, entity_type, entity_id, action,
                   before::text, after::text, reason, ip_address, correlation_id,
                   module_code, project_id, actor_type, changed_fields, user_agent,
                   chain_seq, prev_hash, row_hash, hash_version
            FROM platform.audit_log
            WHERE tenant_id = @tenantId
              AND chain_seq > @afterSeq
              AND (@maxSeq IS NULL OR chain_seq <= @maxSeq)
            ORDER BY chain_seq ASC
            LIMIT @batchSize;
            """;
        cmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
        cmd.Parameters.Add(new NpgsqlParameter("afterSeq", NpgsqlDbType.Bigint) { Value = afterSeq });
        cmd.Parameters.Add(new NpgsqlParameter("maxSeq", NpgsqlDbType.Bigint) { Value = (object?)maxSeq ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("batchSize", NpgsqlDbType.Integer) { Value = batchSize });

        return await ReadVerifyRowsAsync(cmd, ct).ConfigureAwait(false);
    }

    private static async Task<List<VerifyRow>> ReadVerifyRowsAsync(DbCommand cmd, CancellationToken ct)
    {
        var list = new List<VerifyRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new VerifyRow(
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
                ChangedFields: reader.IsDBNull(15) ? null : (string[])reader.GetValue(15),
                UserAgent: reader.IsDBNull(16) ? null : reader.GetString(16),
                ChainSeq: reader.GetInt64(17),
                PrevHash: reader.IsDBNull(18) ? null : (byte[])reader.GetValue(18),
                RowHash: (byte[])reader.GetValue(19),
                HashVersion: reader.GetInt16(20)));
        }

        return list;
    }

    private static async Task<List<AuditLogItemDto>> ReadItemsAsync(DbCommand cmd, CancellationToken ct)
    {
        var items = new List<AuditLogItemDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            items.Add(new AuditLogItemDto(
                Id: reader.GetGuid(0),
                ChainSeq: reader.GetInt64(1),
                At: reader.GetFieldValue<DateTimeOffset>(2),
                UserId: reader.IsDBNull(3) ? null : reader.GetGuid(3),
                ActorType: reader.GetString(4),
                ModuleCode: reader.GetString(5),
                EntityType: reader.GetString(6),
                EntityId: reader.IsDBNull(7) ? null : reader.GetGuid(7),
                ProjectId: reader.IsDBNull(8) ? null : reader.GetGuid(8),
                Action: reader.GetString(9),
                ChangedFields: reader.IsDBNull(10) ? null : (string[])reader.GetValue(10),
                Before: reader.IsDBNull(11) ? null : reader.GetString(11),
                After: reader.IsDBNull(12) ? null : reader.GetString(12),
                Reason: reader.IsDBNull(13) ? null : reader.GetString(13),
                Ip: reader.IsDBNull(14) ? null : reader.GetString(14),
                UserAgent: reader.IsDBNull(15) ? null : reader.GetString(15),
                CorrelationId: reader.IsDBNull(16) ? null : reader.GetGuid(16),
                HashVersion: reader.GetInt16(17)));
        }

        return items;
    }

    private static AuditSearchPageDto BuildPage(List<AuditLogItemDto> rows, int limit)
    {
        var hasMore = rows.Count > limit;
        var pageItems = hasMore ? rows.GetRange(0, limit) : rows;
        var last = hasMore && pageItems.Count > 0 ? pageItems[^1] : null;
        return new AuditSearchPageDto(
            Items: pageItems,
            HasMore: hasMore,
            NextCursorAt: last?.At,
            NextCursorId: last?.Id);
    }

    private async Task<T> ExecuteReadOnlyAsync<T>(
        Guid tenantId,
        Func<DbConnection, DbTransaction, CancellationToken, Task<T>> work,
        IsolationLevel isolationLevel,
        CancellationToken ct)
    {
        DbConnection? conn = null;
        DbTransaction? tx = null;
        Exception? primaryException = null;

        try
        {
            conn = await _connectionFactory(ct).ConfigureAwait(false);
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync(ct).ConfigureAwait(false);
            }

            tx = await conn.BeginTransactionAsync(isolationLevel, ct).ConfigureAwait(false);

            await using (var setupCmd = conn.CreateCommand())
            {
                setupCmd.Transaction = tx;
                setupCmd.CommandText = """
                    SET TRANSACTION READ ONLY;
                    SELECT set_config('app.tenant_id', @tenantId, true);
                    """;
                setupCmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Text) { Value = tenantId.ToString("D") });
                await setupCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            var result = await work(conn, tx, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return result;
        }
        catch (Exception ex)
        {
            primaryException = ex;
            throw;
        }
        finally
        {
            if (tx is not null)
            {
                try
                {
                    await tx.DisposeAsync().ConfigureAwait(false);
                }
                catch when (primaryException is not null)
                {
                }
            }

            if (conn is not null)
            {
                try
                {
                    await conn.DisposeAsync().ConfigureAwait(false);
                }
                catch when (primaryException is not null)
                {
                }
            }
        }
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record VerifyRow(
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
        long ChainSeq,
        byte[]? PrevHash,
        byte[] RowHash,
        short HashVersion);
}

