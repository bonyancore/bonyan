using Construction.Platform.Contracts;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// PLT-216b baseline approval policies seeded idempotently when a tenant is provisioned. Existing
/// tenant policies with the same code are never overwritten; a repeated run inserts nothing.
/// </summary>
public sealed class DefaultApprovalPolicySeeder
{
    public const string PurchaseOrderPolicyCode = "default.purchase_order";
    public const string VariationPolicyCode = "default.variation";
    public const string WriteOffPolicyCode = "default.write_off";

    private readonly string _connectionString;
    private readonly TimeProvider _clock;

    public DefaultApprovalPolicySeeder(IConfiguration configuration, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _clock = clock ?? TimeProvider.System;
    }

    private sealed record DefaultPolicy(
        string Code,
        string RecordType,
        int Priority,
        int TimeoutHours,
        IReadOnlyList<DefaultStep> Steps);

    private sealed record DefaultStep(
        string ApproverSource,
        decimal? LimitAmount,
        string RuleMode,
        int? NOf = null);

    private static readonly IReadOnlyList<DefaultPolicy> Defaults =
    [
        new(
            PurchaseOrderPolicyCode,
            ProcurementApprovalRecordTypes.PurchaseOrder,
            100,
            48,
            [
                new("project_manager", null, "any"),
                new("finance_controller", 50_000m, "any"),
                new("owner_executive", 250_000m, "any")
            ]),
        new(
            VariationPolicyCode,
            "contracts.variation",
            100,
            72,
            [
                new("project_manager", null, "any"),
                new("contracts_manager", 25_000m, "any"),
                new("finance_controller", 100_000m, "any")
            ]),
        new(
            WriteOffPolicyCode,
            "cash.write_off",
            100,
            24,
            [
                new("finance_controller", null, "any"),
                new("owner_executive", 10_000m, "any")
            ])
    ];

    /// <summary>Ensures the default policies exist for the tenant; returns the number inserted.</summary>
    public async Task<int> EnsureDefaultsAsync(
        Guid tenantId,
        string? baseCurrency,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }

        var currency = string.IsNullOrWhiteSpace(baseCurrency)
            ? "EGP"
            : baseCurrency.Trim().ToUpperInvariant();
        var effectiveFrom = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var seeded = 0;

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        foreach (var policy in Defaults)
        {
            var policyId = Guid.CreateVersion7();
            Guid? insertedId;
            await using (var insertPolicy = Command(connection, transaction, """
                INSERT INTO platform.approval_policies
                    (id, tenant_id, code, record_type, min_amount, max_amount, currency, project_id, trade,
                     priority, is_active, effective_from, effective_to, version)
                VALUES
                    (@id, @tenantId, @code, @recordType, 0, NULL, @currency, NULL, NULL,
                     @priority, true, @effectiveFrom, NULL, 1)
                ON CONFLICT (tenant_id, code) DO NOTHING
                RETURNING id;
                """))
            {
                Add(insertPolicy, "id", policyId);
                Add(insertPolicy, "tenantId", tenantId);
                Add(insertPolicy, "code", policy.Code);
                Add(insertPolicy, "recordType", policy.RecordType);
                Add(insertPolicy, "currency", currency);
                Add(insertPolicy, "priority", policy.Priority);
                Add(insertPolicy, "effectiveFrom", effectiveFrom);
                var scalar = await insertPolicy.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                insertedId = scalar is Guid value ? value : null;
            }

            if (insertedId is null)
            {
                continue;
            }

            for (var index = 0; index < policy.Steps.Count; index++)
            {
                var step = policy.Steps[index];
                await using var insertStep = Command(connection, transaction, """
                    INSERT INTO platform.approval_policy_steps
                        (id, tenant_id, policy_id, step_order, approver_source, approver_ids, limit_amount,
                         rule_mode, n_of, timeout_hours, escalation_approver_ids)
                    VALUES
                        (@id, @tenantId, @policyId, @order, @source, @approvers, @limit,
                         @ruleMode, @nOf, @timeoutHours, NULL);
                    """);
                Add(insertStep, "id", Guid.CreateVersion7());
                Add(insertStep, "tenantId", tenantId);
                Add(insertStep, "policyId", insertedId.Value);
                Add(insertStep, "order", index + 1);
                Add(insertStep, "source", step.ApproverSource);
                insertStep.Parameters.Add(new NpgsqlParameter(
                    "approvers", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
                {
                    Value = Array.Empty<Guid>()
                });
                Add(insertStep, "limit", (object?)step.LimitAmount ?? DBNull.Value);
                Add(insertStep, "ruleMode", step.RuleMode);
                Add(insertStep, "nOf", (object?)step.NOf ?? DBNull.Value);
                Add(insertStep, "timeoutHours", policy.TimeoutHours);
                await insertStep.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            seeded++;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return seeded;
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
}
