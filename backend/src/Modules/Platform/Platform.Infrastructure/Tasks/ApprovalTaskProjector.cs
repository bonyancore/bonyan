using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Tasks;
using Construction.Platform.Infrastructure.Approvals;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Tasks;

/// <summary>
/// PLT-220 approval task projector: an assigned approval step creates one idempotent task per
/// resolved approver (source key <c>approval:{stepId}:{userId}</c>).
/// </summary>
public sealed class ApprovalTaskRequestedHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<ApprovalTaskRequestedHandler> logger) : IEventHandler<ApprovalRequestedEventV1>
{
    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<ApprovalRequestedEventV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();

        // PLT-216b: close tasks left open by the previous step before projecting the new active step.
        await tasks.ResolveApprovalTasksAsync(
            envelope.TenantId,
            payload.Id,
            payload.RecordType,
            payload.RecordId,
            "step_advanced",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);

        foreach (var approverId in payload.ApproverIds.Distinct())
        {
            if (approverId == Guid.Empty)
            {
                continue;
            }

            var created = await tasks.ProjectApprovalTaskAsync(
                envelope.TenantId,
                payload.Id,
                payload.RecordType,
                payload.RecordId,
                payload.RecordNumber,
                approverId,
                envelope.ProjectId,
                envelope.ActorId ?? Guid.Empty,
                cancellationToken).ConfigureAwait(false);

            if (created && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Projected approval task for instance {InstanceId} and approver {ApproverId}.",
                    payload.Id,
                    approverId);
            }
        }
    }
}

/// <summary>
/// PLT-220 source resolution: a decided approval completes the deciding approver's task and cancels
/// the remaining open approval tasks for the same source record.
/// </summary>
public sealed class ApprovalOutcomeTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<ApprovalOutcomeTaskHandler> logger) : IEventHandler<ApprovalOutcomeEvent>
{
    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();

        var affected = await tasks.ResolveApprovalTasksAsync(
            envelope.TenantId,
            payload.Id,
            payload.RecordType,
            payload.RecordId,
            payload.Status,
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);

        if (affected > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Resolved {Count} approval task(s) for instance {InstanceId} with outcome {Outcome}.",
                affected,
                payload.Id,
                payload.Status);
        }
    }
}
