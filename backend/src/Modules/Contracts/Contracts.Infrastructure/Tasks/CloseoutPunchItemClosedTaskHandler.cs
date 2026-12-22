using Construction.Closeout.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>
/// When a raised snag closes at its source, the linked snag task is resolved.
/// </summary>
public sealed class CloseoutPunchItemClosedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<CloseoutPunchItemClosedTaskHandler> logger) : IEventHandler<CloseoutPunchItemClosedV1>
{
    public string ModuleCode => "contracts";

    public async Task HandleAsync(
        EventEnvelope<CloseoutPunchItemClosedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.PunchItemId == Guid.Empty)
        {
            logger.LogWarning("Skipping snag close task without tenant or punch item for event {EventId}.", envelope.EventId);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetService<ISystemTaskGateway>();
        if (tasks is null)
        {
            return;
        }

        await tasks.ResolveSystemTaskAsync(
            envelope.TenantId,
            $"closeout.punch_item.raised:{payload.PunchItemId}",
            $"Snag {payload.PunchNo} closed ({payload.ClosureKind}).",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}