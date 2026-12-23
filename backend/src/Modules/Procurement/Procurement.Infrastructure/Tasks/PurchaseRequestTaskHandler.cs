using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Construction.Procurement.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Procurement.Infrastructure.Tasks;

/// <summary>
/// An approved purchase request needs sourcing. The task goes to the active procurement officer
/// on the project, or to the project manager when no procurement officer is assigned.
/// </summary>
public sealed class PurchaseRequestApprovedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<PurchaseRequestApprovedTaskHandler> logger) : IEventHandler<PurchaseRequestApprovedEvent>
{
    public string ModuleCode => "procurement";

    public async Task HandleAsync(
        EventEnvelope<PurchaseRequestApprovedEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ProjectId == Guid.Empty)
        {
            logger.LogWarning("Skipping purchase request task without tenant or project for event {EventId}.", envelope.EventId);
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
            $"purchase_request.approved:{payload.Id}",
            "action",
            $"Source purchase request {payload.PrNumber}",
            "procurement.purchase_request",
            payload.Id,
            ["procurement_officer", "project_manager"],
            envelope.ActorId ?? Guid.Empty,
            SourceNumber: payload.PrNumber,
            SourceTitle: $"Purchase request {payload.PrNumber}",
            Link: $"/procurement/purchase-requests/{payload.Id}",
            Priority: "normal"), cancellationToken)
            .ConfigureAwait(false);
    }
}
