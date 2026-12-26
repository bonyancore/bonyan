using System.Text.Json;
using Construction.Platform.Contracts;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// PLT-216b tenant-scoped overdue approval processor. Runs in one READ COMMITTED transaction with
/// the tenant GUC and row locks, emits one reminder per overdue step and one escalation when an
/// escalation approver set is configured, then records the timestamps so a re-run is a no-op.
/// </summary>
public sealed class ApprovalEscalationProcessor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _connectionString;
    private readonly TimeProvider _clock;

    public ApprovalEscalationProcessor(IConfiguration configuration, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _clock = clock ?? TimeProvider.System;
    }

    private sealed record OverdueStep(
        Guid StepId,
        Guid InstanceId,
        int StepOrder,
        Guid[] ApproverIds,
        int TimeoutHours,
        Guid[] EscalationApproverIds,
        DateTimeOffset ActivatedAt,
        DateTimeOffset? RemindedAt,
        DateTimeOffset? EscalatedAt,
        string RecordType,
        Guid RecordId,
        string? RecordNumber,
        decimal Amount,
        string Currency,
        Guid? ProjectId);

    public Task<int> ProcessTenantAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        ProcessTenantAsync(tenantId, _clock.GetUtcNow(), cancellationToken);

    public async Task<int> ProcessTenantAsync(
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var overdue = new List<OverdueStep>();
        await using (var select = Command(connection, transaction, """
            SELECT st.id, st.instance_id, st.step_order, st.approver_ids, st.timeout_hours,
                   st.escalation_approver_ids, st.activated_at, st.reminded_at, st.escalated_at,
                   i.record_type, i.record_id, i.record_number, i.amount, i.currency, i.project_id
            FROM platform.approval_steps st
            JOIN platform.approval_instances i
              ON i.id = st.instance_id AND i.tenant_id = st.tenant_id
            WHERE st.tenant_id = @tenantId
              AND i.status = 'pending'
              AND st.status = 'pending'
              AND st.step_order = i.current_step
              AND st.timeout_hours IS NOT NULL
              AND st.activated_at IS NOT NULL
              AND st.activated_at + make_interval(hours => st.timeout_hours) <= @now
              AND (st.reminded_at IS NULL
                   OR (st.escalated_at IS NULL
                       AND st.escalation_approver_ids IS NOT NULL
                       AND cardinality(st.escalation_approver_ids) > 0))
            ORDER BY st.activated_at ASC, st.id ASC
            FOR UPDATE OF st;
            """))
        {
            Add(select, "tenantId", tenantId);
            Add(select, "now", now);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                overdue.Add(new OverdueStep(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetInt32(2),
                    reader.IsDBNull(3) ? [] : reader.GetFieldValue<Guid[]>(3),
                    reader.GetInt32(4),
                    reader.IsDBNull(5) ? [] : reader.GetFieldValue<Guid[]>(5),
                    reader.GetFieldValue<DateTimeOffset>(6),
                    reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7),
                    reader.IsDBNull(8) ? null : reader.GetFieldValue<DateTimeOffset>(8),
                    reader.GetString(9),
                    reader.GetGuid(10),
                    reader.IsDBNull(11) ? null : reader.GetString(11),
                    reader.GetDecimal(12),
                    reader.GetString(13).Trim(),
                    reader.IsDBNull(14) ? null : reader.GetGuid(14)));
            }
        }

        var emitted = 0;
        foreach (var step in overdue)
        {
            var overdueHours = Math.Max(1, (int)Math.Floor((now - step.ActivatedAt).TotalHours));

            if (step.RemindedAt is null)
            {
                await ExecuteAsync(connection, transaction, """
                    UPDATE platform.approval_steps
                    SET reminded_at = @now
                    WHERE tenant_id = @tenantId AND id = @id;
                    """, command =>
                {
                    Add(command, "now", now);
                    Add(command, "tenantId", tenantId);
                    Add(command, "id", step.StepId);
                }, cancellationToken).ConfigureAwait(false);

                await PublishOverdueAsync(
                    connection, transaction, tenantId, now, step,
                    ApprovalOverdueEventV1.ReminderKind, overdueHours, step.ApproverIds, cancellationToken)
                    .ConfigureAwait(false);
                emitted++;
            }

            if (step.EscalatedAt is null && step.EscalationApproverIds.Length > 0)
            {
                await using (var escalate = Command(connection, transaction, """
                    UPDATE platform.approval_steps
                    SET escalated_at = @now,
                        approver_ids = ARRAY(SELECT DISTINCT unnest(approver_ids || @escalation))
                    WHERE tenant_id = @tenantId AND id = @id;
                    """))
                {
                    Add(escalate, "now", now);
                    Add(escalate, "tenantId", tenantId);
                    Add(escalate, "id", step.StepId);
                    AddArray(escalate, "escalation", step.EscalationApproverIds);
                    await escalate.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await PublishOverdueAsync(
                    connection, transaction, tenantId, now, step,
                    ApprovalOverdueEventV1.EscalationKind, overdueHours, step.EscalationApproverIds, cancellationToken)
                    .ConfigureAwait(false);
                emitted++;
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return emitted;
    }

    private static async Task PublishOverdueAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        DateTimeOffset occurredAt,
        OverdueStep step,
        string kind,
        int overdueHours,
        IReadOnlyList<Guid> approverIds,
        CancellationToken cancellationToken)
    {
        var payload = ApprovalOverdueEventV1.Create(
            step.InstanceId,
            kind,
            step.StepId,
            step.StepOrder,
            step.RecordType,
            step.RecordId,
            step.RecordNumber,
            step.Amount,
            step.Currency,
            overdueHours,
            approverIds);

        await using var command = Command(connection, transaction, """
            INSERT INTO platform.outbox
                (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                 occurred_at, attempts, next_attempt_at, correlation_id, causation_id, actor_id, project_id)
            VALUES
                (@id, @tenantId, 'approval_instance', @aggregateId, 1, @type, @payload::jsonb,
                 @occurredAt, 0, @occurredAt, @correlationId, NULL, NULL, @projectId);
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "aggregateId", step.InstanceId);
        Add(command, "type", ApprovalOverdueEventV1.EventTypeName);
        Add(command, "payload", JsonSerializer.Serialize(payload, JsonOptions));
        Add(command, "occurredAt", occurredAt);
        Add(command, "correlationId", Guid.CreateVersion7());
        Add(command, "projectId", (object?)step.ProjectId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
        command.Parameters.AddWithValue("tenantId", tenantId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        Action<NpgsqlCommand> bind,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, sql);
        bind(command);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static NpgsqlCommand Command(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    private static void Add(NpgsqlCommand command, string name, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, value));

    private static void AddArray(NpgsqlCommand command, string name, Guid[] values) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid)
        {
            Value = values
        });
}
