using Construction.Closeout.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>
/// A raised snag needs site action. The task goes to the active superintendent, or to the project
/// manager when no superintendent is assigned. Critical snags are urgent.
/// </summary>
public sealed class CloseoutPunchItemRaisedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<CloseoutPunchItemRaisedTaskHandler> logger) : IEventHandler<CloseoutPunchItemRaisedV1>
{
    public string ModuleCode => "contracts";

    public async Task HandleAsync(
        EventEnvelope<CloseoutPunchItemRaisedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        var projectId = payload?.ProjectId ?? envelope.ProjectId ?? Guid.Empty;
        if (payload is null || envelope.TenantId == Guid.Empty || projectId == Guid.Empty)
        {
            logger.LogWarning("Skipping snag task without tenant or project for event {EventId}.", envelope.EventId);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetService<ISystemTaskGateway>();
        if (tasks is null)
        {
            return;
        }

        await tasks.EnsureSystemTaskAsync(new SystemTaskRequest(
            envelope.TenantId,
            projectId,
            $"closeout.punch_item.raised:{payload.PunchItemId}",
            "snag",
            $"Close snag {payload.PunchNo}",
            "closeout.punch_item",
            payload.PunchItemId,
            ["superintendent", "project_manager"],
            envelope.ActorId ?? Guid.Empty,
            SourceNumber: payload.PunchNo,
            SourceTitle: $"Snag {payload.PunchNo}",
            Priority: payload.IsCritical ? "urgent" : "high",
            Description: $"{payload.Severity} severity, {payload.Phase} phase."), cancellationToken)
            .ConfigureAwait(false);
    }
}
