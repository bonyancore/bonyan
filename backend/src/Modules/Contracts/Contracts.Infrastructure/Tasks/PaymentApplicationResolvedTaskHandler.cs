using Construction.Contracts.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>A certified payment application resolves the submitted review task.</summary>
public sealed class PaymentApplicationCertifiedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<PaymentApplicationCertifiedTaskHandler> logger) : IEventHandler<PaymentApplicationCertifiedV1>
{
    public string ModuleCode => "contracts";

    public async Task HandleAsync(
        EventEnvelope<PaymentApplicationCertifiedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ApplicationId == Guid.Empty)
        {
            logger.LogWarning("Skipping payment application certification task sync for event {EventId}.", envelope.EventId);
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
            $"payment_application.submitted:{payload.ApplicationId}",
            "Payment application certified by the client.",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>A cancelled payment application resolves the submitted review task.</summary>
public sealed class PaymentApplicationCancelledTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<PaymentApplicationCancelledTaskHandler> logger) : IEventHandler<PaymentApplicationCancelledV1>
{
    public string ModuleCode => "contracts";

    public async Task HandleAsync(
        EventEnvelope<PaymentApplicationCancelledV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ApplicationId == Guid.Empty)
        {
            logger.LogWarning("Skipping payment application cancellation task sync for event {EventId}.", envelope.EventId);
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
            $"payment_application.submitted:{payload.ApplicationId}",
            "Payment application cancelled.",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}
