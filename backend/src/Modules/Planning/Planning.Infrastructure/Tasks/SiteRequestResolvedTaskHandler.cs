using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Construction.Planning.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Planning.Infrastructure.Tasks;

public sealed class SiteRequestCompletedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<SiteRequestCompletedTaskHandler> logger) : IEventHandler<SiteRequestCompletedV1>
{
    public string ModuleCode => "planning";

    public async Task HandleAsync(
        EventEnvelope<SiteRequestCompletedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.SiteRequestId == Guid.Empty)
        {
            logger.LogWarning("Skipping site request completion task sync for event {EventId}.", envelope.EventId);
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
            $"site_request.confirmed:{payload.SiteRequestId}",
            "Site request completed.",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SiteRequestCancelledTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<SiteRequestCancelledTaskHandler> logger) : IEventHandler<SiteRequestCancelledV1>
{
    public string ModuleCode => "planning";

    public async Task HandleAsync(
        EventEnvelope<SiteRequestCancelledV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.SiteRequestId == Guid.Empty)
        {
            logger.LogWarning("Skipping site request cancellation task sync for event {EventId}.", envelope.EventId);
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
            $"site_request.confirmed:{payload.SiteRequestId}",
            "Site request cancelled.",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}