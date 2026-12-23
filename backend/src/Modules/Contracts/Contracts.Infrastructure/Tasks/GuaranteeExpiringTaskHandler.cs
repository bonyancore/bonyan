using Construction.Contracts.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>
/// An expiring guarantee needs follow-up. The task goes to the active contracts manager on the
/// project, or to the project manager when no contracts manager is assigned. Guarantees expiring
/// within seven days are high priority.
/// </summary>
public sealed class GuaranteeExpiringTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<GuaranteeExpiringTaskHandler> logger) : IEventHandler<GuaranteeExpiringV1>
{
    public string ModuleCode => "contracts";

    public async Task HandleAsync(
        EventEnvelope<GuaranteeExpiringV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping guarantee expiry task without tenant or project for event {EventId}.", envelope.EventId);
            return;
        }
        var projectId = payload.ProjectId != Guid.Empty ? payload.ProjectId : (envelope.ProjectId ?? Guid.Empty);
        if (projectId == Guid.Empty)
        {
            logger.LogWarning("Skipping guarantee expiry task without tenant or project for event {EventId}.", envelope.EventId);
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
            $"guarantee.expiring:{payload.GuaranteeId}:{payload.ExpiryDate:yyyy-MM-dd}",
            "action",
            $"Renew guarantee expiring {payload.ExpiryDate:yyyy-MM-dd}",
            "contracts.guarantee",
            payload.GuaranteeId,
            ["contracts_manager", "project_manager"],
            envelope.ActorId ?? Guid.Empty,
            SourceNumber: payload.GuaranteeType,
            SourceTitle: $"Guarantee expiring {payload.ExpiryDate:yyyy-MM-dd}",
            Link: $"/contracts/{payload.ContractId}/guarantees/{payload.GuaranteeId}",
            DueDate: payload.ExpiryDate,
            Priority: payload.DaysLeft <= 7 ? "high" : "normal",
            Description: $"{payload.DaysLeft} days left."), cancellationToken)
            .ConfigureAwait(false);
    }
}