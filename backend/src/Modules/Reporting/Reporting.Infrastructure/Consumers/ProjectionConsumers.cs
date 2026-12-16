using Construction.Core.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Planning.Contracts.Events;
using Construction.Reporting.Contracts;

namespace Construction.Reporting.Infrastructure.Consumers;

/// <summary>
/// One upsert per event, on the consumer's own transaction. Events may arrive in any order, so every
/// statement creates the row it needs and fills only what its event knows.
/// </summary>
internal abstract class ProjectionConsumer<TEvent>(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : IdempotentConsumer<TEvent>(eventStore, tenantSetter)
    where TEvent : IIntegrationEvent
{
    public override string ModuleCode => ModuleInfo.EntitlementCode;

    protected static async Task ExecuteAsync(
        EventEnvelope<TEvent> envelope, IConsumerTransactionContext context, string sql,
        CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        if (context.DbConnection is null || context.DbTransaction is null)
            throw new InvalidOperationException("Reporting projections require an ADO.NET transaction.");

        await using var command = context.DbConnection.CreateCommand();
        command.Transaction = context.DbTransaction;
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant::text, true); " + sql;
        foreach (var (name, value) in parameters.Append(("tenant", envelope.TenantId)).Append(("at", envelope.OccurredAt.ToUniversalTime())))
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ProjectCreatedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<ProjectCreatedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.project_created";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<ProjectCreatedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken)
    {
        var e = envelope.Payload;
        return ExecuteAsync(envelope, context, """
            INSERT INTO reporting.rm_project (tenant_id, project_id, code, name_ar, status, currency, as_of)
            VALUES (@tenant, @project, @code, @name, @status, @currency, @at)
            ON CONFLICT (tenant_id, project_id) DO UPDATE SET
                code = excluded.code, name_ar = excluded.name_ar, currency = excluded.currency,
                status = coalesce(reporting.rm_project.status, excluded.status);
            """, cancellationToken,
            ("project", e.ProjectId), ("code", e.Code), ("name", e.NameAr), ("status", e.Status), ("currency", e.ContractCurrency));
    }
}

internal static class ProjectStatusSql
{
    public const string Upsert = """
        INSERT INTO reporting.rm_project (tenant_id, project_id, status, as_of)
        VALUES (@tenant, @project, @status, @at)
        ON CONFLICT (tenant_id, project_id) DO UPDATE SET status = excluded.status, as_of = greatest(reporting.rm_project.as_of, excluded.as_of);
        """;
}

internal sealed class ProjectActivatedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<ProjectActivatedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.project_activated";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<ProjectActivatedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken) =>
        ExecuteAsync(envelope, context, ProjectStatusSql.Upsert, cancellationToken,
            ("project", envelope.Payload.ProjectId), ("status", "active"));
}

internal sealed class ProjectStatusChangedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<ProjectStatusChangedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.project_status_changed";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<ProjectStatusChangedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken) =>
        ExecuteAsync(envelope, context, ProjectStatusSql.Upsert, cancellationToken,
            ("project", envelope.Payload.ProjectId), ("status", envelope.Payload.To));
}

internal sealed class WorkPackageCreatedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<WorkPackageCreatedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.work_package_created";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<WorkPackageCreatedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken)
    {
        var e = envelope.Payload;
        return ExecuteAsync(envelope, context, """
            INSERT INTO reporting.rm_trade_scorecard (tenant_id, project_id, work_package_id, code, name_ar, as_of)
            VALUES (@tenant, @project, @wp, @code, @name, @at)
            ON CONFLICT (tenant_id, project_id, work_package_id) DO UPDATE SET code = excluded.code, name_ar = excluded.name_ar;
            """, cancellationToken,
            ("project", e.ProjectId), ("wp", e.WorkPackageId), ("code", e.Code), ("name", e.NameAr));
    }
}

internal sealed class WorkPackageUpdatedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<WorkPackageUpdatedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.work_package_updated";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<WorkPackageUpdatedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken) =>
        envelope.Payload.NameAr is not { } name
            ? Task.CompletedTask
            : ExecuteAsync(envelope, context, """
                UPDATE reporting.rm_trade_scorecard SET name_ar = @name
                WHERE tenant_id = @tenant AND project_id = @project AND work_package_id = @wp;
                """, cancellationToken,
                ("project", envelope.Payload.ProjectId), ("wp", envelope.Payload.WorkPackageId), ("name", name));
}

internal sealed class WorkPackageArchivedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<WorkPackageArchivedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.work_package_archived";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<WorkPackageArchivedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken) =>
        ExecuteAsync(envelope, context, """
            INSERT INTO reporting.rm_trade_scorecard (tenant_id, project_id, work_package_id, is_archived, as_of)
            VALUES (@tenant, @project, @wp, true, @at)
            ON CONFLICT (tenant_id, project_id, work_package_id) DO UPDATE SET is_archived = true;
            """, cancellationToken,
            ("project", envelope.Payload.ProjectId), ("wp", envelope.Payload.WorkPackageId));
}

internal sealed class ProgressVerifiedProjection(IProcessedEventStore eventStore, ITenantSetter tenantSetter)
    : ProjectionConsumer<ProgressVerifiedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "reporting.progress_verified";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<ProgressVerifiedV1> envelope, IConsumerTransactionContext context, CancellationToken cancellationToken)
    {
        if (envelope.ProjectId is not Guid project)
            throw new InvalidOperationException($"Progress event '{envelope.EventId}' has no project id.");

        var e = envelope.Payload;
        return ExecuteAsync(envelope, context, """
            INSERT INTO reporting.rm_trade_scorecard (tenant_id, project_id, work_package_id, actual_pct, as_of)
            VALUES (@tenant, @project, @wp, @wpPct, @at)
            ON CONFLICT (tenant_id, project_id, work_package_id) DO UPDATE SET actual_pct = excluded.actual_pct, as_of = excluded.as_of
            WHERE reporting.rm_trade_scorecard.actual_pct IS NULL OR reporting.rm_trade_scorecard.as_of <= excluded.as_of;

            INSERT INTO reporting.rm_project (tenant_id, project_id, actual_pct, as_of)
            VALUES (@tenant, @project, @projectPct, @at)
            ON CONFLICT (tenant_id, project_id) DO UPDATE SET actual_pct = excluded.actual_pct, as_of = excluded.as_of
            WHERE reporting.rm_project.actual_pct IS NULL OR reporting.rm_project.as_of <= excluded.as_of;
            """, cancellationToken,
            ("project", project), ("wp", e.WorkPackageId), ("wpPct", e.WpPctVerified / 100m), ("projectPct", e.ProjectPctVerified / 100m));
    }
}
