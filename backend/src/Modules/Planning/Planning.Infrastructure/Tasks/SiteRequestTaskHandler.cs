using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Construction.Planning.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Planning.Infrastructure.Tasks;

/// <summary>
/// A confirmed site request needs procurement action. The task goes to the active procurement
/// officer on the project, or to the project manager when no procurement officer is assigned.
/// </summary>
public sealed class SiteRequestConfirmedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<SiteRequestConfirmedTaskHandler> logger) : IEventHandler<SiteRequestConfirmedV1>
{
    public string ModuleCode => "planning";

    public async Task HandleAsync(
        EventEnvelope<SiteRequestConfirmedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        var projectId = envelope.ProjectId ?? Guid.Empty;
        if (payload is null || envelope.TenantId == Guid.Empty || projectId == Guid.Empty)
        {
            logger.LogWarning("Skipping site request task without tenant or project for event {EventId}.", envelope.EventId);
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
            $"site_request.confirmed:{payload.SiteRequestId}",
            "action",
            $"Process site request {payload.RequestNo}",
            "planning.site_request",
            payload.SiteRequestId,
            ["procurement_officer", "project_manager"],
            payload.ConfirmedBy,
            SourceNumber: payload.RequestNo,
            SourceTitle: $"Site request {payload.RequestNo}",
            Link: $"/site/requests/{payload.SiteRequestId}",
            DueDate: payload.NeededByDate,
            Priority: payload.Priority is "urgent" or "high" ? payload.Priority : "normal"), cancellationToken)
            .ConfigureAwait(false);
    }
}
