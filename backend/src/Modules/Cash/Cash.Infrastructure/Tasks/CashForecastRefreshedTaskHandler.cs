using Construction.Cash.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Cash.Infrastructure.Tasks;

/// <summary>
/// A refreshed forecast with no deficit weeks resolves the open cash shortfall task for the project.
/// </summary>
public sealed class CashForecastRefreshedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<CashForecastRefreshedTaskHandler> logger) : IEventHandler<ForecastRefreshedV1>
{
    public string ModuleCode => "cash";

    public async Task HandleAsync(
        EventEnvelope<ForecastRefreshedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ProjectId == Guid.Empty)
        {
            logger.LogWarning("Skipping cash forecast task sync without tenant or project for event {EventId}.", envelope.EventId);
            return;
        }

        if (payload.DeficitWeeks > 0)
        {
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
            $"cash.shortfall:{payload.ProjectId}",
            "Cash forecast no longer shows a shortfall.",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}
