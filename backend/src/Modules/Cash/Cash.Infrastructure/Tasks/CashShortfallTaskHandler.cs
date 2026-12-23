using Construction.Cash.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Cash.Infrastructure.Tasks;

/// <summary>
/// A detected cash shortfall needs action. The task goes to the active finance controller on
/// the project, or to the project manager when no finance controller is assigned.
/// </summary>
public sealed class CashShortfallTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<CashShortfallTaskHandler> logger) : IEventHandler<ShortfallDetectedV1>
{
    public string ModuleCode => "cash";

    public async Task HandleAsync(
        EventEnvelope<ShortfallDetectedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ProjectId == Guid.Empty)
        {
            logger.LogWarning("Skipping cash shortfall task without tenant or project for event {EventId}.", envelope.EventId);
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
            $"cash.shortfall:{payload.ProjectId}",
            "action",
            $"Address cash shortfall from {payload.FirstShortfallWeek:yyyy-MM-dd}",
            "cash.forecast",
            payload.ProjectId,
            ["finance_controller", "project_manager"],
            envelope.ActorId ?? Guid.Empty,
            SourceNumber: payload.ShortfallWeekCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            SourceTitle: $"Cash shortfall ({payload.ShortfallWeekCount} week(s))",
            Link: "/cash/forecast",
            DueDate: payload.FirstShortfallWeek,
            Priority: "high",
            Description: $"Lowest balance {payload.LowestBalance}; floor {payload.FloorAmount}."), cancellationToken)
            .ConfigureAwait(false);
    }
}