using Construction.Contracts.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>
/// A payment application submitted to the client needs contract review. The task goes to the
/// active contracts manager, or to the project manager when no contracts manager is assigned.
/// </summary>
public sealed class PaymentApplicationSubmittedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<PaymentApplicationSubmittedTaskHandler> logger) : IEventHandler<PaymentApplicationSubmittedV1>
{
    public string ModuleCode => "contracts";

    public async Task HandleAsync(
        EventEnvelope<PaymentApplicationSubmittedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ProjectId == Guid.Empty)
        {
            logger.LogWarning("Skipping payment application task without tenant or project for event {EventId}.", envelope.EventId);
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
            payload.ProjectId,
            $"payment_application.submitted:{payload.ApplicationId}",
            "review",
            $"Review payment application {payload.ApplicationNumber}",
            "contracts.payment_application",
            payload.ApplicationId,
            ["contracts_manager", "project_manager"],
            envelope.ActorId ?? Guid.Empty,
            SourceNumber: payload.ApplicationNumber,
            SourceTitle: $"Payment application {payload.ApplicationNumber}",
            Link: $"/contracts/payment-applications/{payload.ApplicationId}",
            Priority: "high"), cancellationToken)
            .ConfigureAwait(false);
    }
}
