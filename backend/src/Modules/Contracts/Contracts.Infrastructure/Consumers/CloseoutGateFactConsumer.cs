using System.Data.Common;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Consumers;

/// <summary>
/// Local inbound event contracts for Spec 13 §8.1 / Spec 09 §8.2 closeout events.
/// Defined locally because the Closeout module is not yet implemented in Release 1.
/// </summary>
[EventType(EventTypeName)]
public sealed record CloseoutHandoverCompletedV1(
    Guid HandoverPackageId,
    string PackageNo,
    Guid ProjectId,
    Guid? ContractId,
    string HandoverType,
    DateOnly HandoverCompletedOn,
    int OpenCriticalCount,
    int OpenCount) : IIntegrationEvent
{
    public const string EventTypeName = "closeout.handover.completed.v1";
}

[EventType(EventTypeName)]
public sealed record CloseoutPunchItemRaisedV1(
    Guid PunchItemId,
    string PunchNo,
    Guid ProjectId,
    Guid WorkPackageId,
    string Severity,
    bool IsCritical,
    string Phase,
    int OpenCount,
    int OpenCriticalCount) : IIntegrationEvent
{
    public const string EventTypeName = "closeout.punch_item.raised.v1";
}

[EventType(EventTypeName)]
public sealed record CloseoutPunchItemClosedV1(
    Guid PunchItemId,
    string PunchNo,
    Guid ProjectId,
    Guid WorkPackageId,
    string Severity,
    bool IsCritical,
    string Phase,
    string ClosureKind,
    int OpenCount,
    int OpenCriticalCount) : IIntegrationEvent
{
    public const string EventTypeName = "closeout.punch_item.closed.v1";
}

internal static class CloseoutGateFactProjectionHelper
{
    public static async Task<ContractsDbContext> CreateTransactionDbAsync(
        TenantId tenantId,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        if (context.DbConnection is not DbConnection dbConnection ||
            context.DbTransaction is not DbTransaction dbTransaction)
        {
            throw new InvalidOperationException("CloseoutGateFact consumer requires an active ADO.NET transaction.");
        }

        await using (var setTenant = dbConnection.CreateCommand())
        {
            setTenant.Transaction = dbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var p = setTenant.CreateParameter();
            p.ParameterName = "tenantId";
            p.Value = tenantId.Value.ToString();
            setTenant.Parameters.Add(p);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var options = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(dbConnection)
            .Options;

        var db = new ContractsDbContext(options, new ConsumerTenantContext(tenantId));
        await db.Database.UseTransactionAsync(dbTransaction, cancellationToken).ConfigureAwait(false);
        return db;
    }

    public static bool TryMapPunchPhaseToHandoverType(string? phase, out CloseoutHandoverType handoverType)
    {
        switch (phase?.Trim().ToLowerInvariant())
        {
            case "pre_handover":
                handoverType = CloseoutHandoverType.Preliminary;
                return true;
            case "dlp":
            case "final_inspection":
                handoverType = CloseoutHandoverType.Final;
                return true;
            default:
                handoverType = default;
                return false;
        }
    }

    public static async Task UpsertPunchCountsAsync(
        TenantId tenantId,
        Guid projectId,
        string? phase,
        int openCriticalCount,
        int openCount,
        Guid eventId,
        DateTimeOffset asOf,
        IConsumerTransactionContext context,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (projectId == Guid.Empty)
        {
            logger.LogWarning("Skipping closeout punch event {EventId} without ProjectId.", eventId);
            return;
        }

        if (!TryMapPunchPhaseToHandoverType(phase, out var handoverType))
        {
            logger.LogWarning(
                "Skipping closeout punch event {EventId} with unrecognized phase '{Phase}'.",
                eventId,
                phase);
            return;
        }

        await using var db = await CreateTransactionDbAsync(tenantId, context, cancellationToken).ConfigureAwait(false);
        var existing = await db.CloseoutGateFacts
            .FirstOrDefaultAsync(
                f => f.TenantId == tenantId && f.ProjectId == projectId && f.HandoverType == handoverType,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            db.CloseoutGateFacts.Add(CloseoutGateFact.CreateFromPunchCounts(
                tenantId,
                projectId,
                handoverType,
                openCriticalCount,
                openCount,
                asOf,
                eventId));
        }
        else
        {
            existing.ApplyPunchCounts(openCriticalCount, openCount, asOf, eventId);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Consumes <c>closeout.handover.completed.v1</c> and upserts <c>contracts.closeout_gate_facts</c> (Spec 09 §8.2).
/// </summary>
public sealed class CloseoutHandoverCompletedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    TimeProvider timeProvider,
    ILogger<CloseoutHandoverCompletedConsumer> logger) : IdempotentConsumer<CloseoutHandoverCompletedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "contracts";
    public override string ConsumerName => "contracts.closeout_handover_completed";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<CloseoutHandoverCompletedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        var projectId = payload.ProjectId != Guid.Empty ? payload.ProjectId : (envelope.ProjectId ?? Guid.Empty);
        if (projectId == Guid.Empty)
        {
            logger.LogWarning("Skipping closeout.handover.completed.v1 {EventId} without ProjectId.", envelope.EventId);
            return;
        }

        if (!ContractEnumExtensions.TryParseCloseoutHandoverType(payload.HandoverType, out var handoverType))
        {
            logger.LogWarning(
                "Skipping closeout.handover.completed.v1 {EventId} with invalid handoverType '{HandoverType}'.",
                envelope.EventId,
                payload.HandoverType);
            return;
        }

        var tenantId = new TenantId(envelope.TenantId);
        var asOf = envelope.OccurredAt == default ? timeProvider.GetUtcNow() : envelope.OccurredAt;

        await using var db = await CloseoutGateFactProjectionHelper
            .CreateTransactionDbAsync(tenantId, context, cancellationToken)
            .ConfigureAwait(false);

        var existing = await db.CloseoutGateFacts
            .FirstOrDefaultAsync(
                f => f.TenantId == tenantId && f.ProjectId == projectId && f.HandoverType == handoverType,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            db.CloseoutGateFacts.Add(CloseoutGateFact.CreateFromHandover(
                tenantId,
                projectId,
                handoverType,
                payload.HandoverPackageId,
                payload.HandoverCompletedOn,
                payload.OpenCriticalCount,
                payload.OpenCount,
                asOf,
                envelope.EventId));
        }
        else
        {
            existing.ApplyHandoverCompleted(
                payload.HandoverPackageId,
                payload.HandoverCompletedOn,
                payload.OpenCriticalCount,
                payload.OpenCount,
                asOf,
                envelope.EventId);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Consumes <c>closeout.punch_item.raised.v1</c> and updates <c>contracts.closeout_gate_facts</c> (Spec 09 §8.2).
/// </summary>
public sealed class CloseoutPunchItemRaisedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    TimeProvider timeProvider,
    ILogger<CloseoutPunchItemRaisedConsumer> logger) : IdempotentConsumer<CloseoutPunchItemRaisedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "contracts";
    public override string ConsumerName => "contracts.closeout_punch_item_raised";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<CloseoutPunchItemRaisedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        var projectId = payload.ProjectId != Guid.Empty ? payload.ProjectId : (envelope.ProjectId ?? Guid.Empty);
        var asOf = envelope.OccurredAt == default ? timeProvider.GetUtcNow() : envelope.OccurredAt;

        return CloseoutGateFactProjectionHelper.UpsertPunchCountsAsync(
            new TenantId(envelope.TenantId),
            projectId,
            payload.Phase,
            payload.OpenCriticalCount,
            payload.OpenCount,
            envelope.EventId,
            asOf,
            context,
            logger,
            cancellationToken);
    }
}

/// <summary>
/// Consumes <c>closeout.punch_item.closed.v1</c> and updates <c>contracts.closeout_gate_facts</c> (Spec 09 §8.2).
/// </summary>
public sealed class CloseoutPunchItemClosedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    TimeProvider timeProvider,
    ILogger<CloseoutPunchItemClosedConsumer> logger) : IdempotentConsumer<CloseoutPunchItemClosedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "contracts";
    public override string ConsumerName => "contracts.closeout_punch_item_closed";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<CloseoutPunchItemClosedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        var projectId = payload.ProjectId != Guid.Empty ? payload.ProjectId : (envelope.ProjectId ?? Guid.Empty);
        var asOf = envelope.OccurredAt == default ? timeProvider.GetUtcNow() : envelope.OccurredAt;

        return CloseoutGateFactProjectionHelper.UpsertPunchCountsAsync(
            new TenantId(envelope.TenantId),
            projectId,
            payload.Phase,
            payload.OpenCriticalCount,
            payload.OpenCount,
            envelope.EventId,
            asOf,
            context,
            logger,
            cancellationToken);
    }
}
