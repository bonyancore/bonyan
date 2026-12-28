using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// PLT-209 Phase 4: the two Cost events that already exist notify the tenant users who may view
/// budgets. Cost owns the event; Platform owns delivery. The audience comes from the tenant RBAC
/// data through <see cref="INotificationAudienceResolver"/> — no invented role names.
/// </summary>
public sealed class BudgetApprovedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    INotificationAudienceResolver audience,
    ILogger<BudgetApprovedNotificationHandler> logger) : IEventHandler<BudgetApprovedV1>
{
    public const string TemplateCode = "cost.budget_approved";

    public string ModuleCode => "cost";

    public async Task HandleAsync(
        EventEnvelope<BudgetApprovedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null)
        {
            return;
        }

        await BudgetNotificationAudience.SendAsync(
            scopeFactory, tenantSetter, audience, logger, envelope.TenantId,
            TemplateCode,
            payload.ProjectId,
            $"cost.budget/{payload.BudgetId}",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["version"] = payload.Version,
                ["amount"] = payload.TotalAmount,
                ["currency"] = payload.Currency
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Notifies the budget audience that a later version replaced an earlier one.</summary>
public sealed class BudgetRevisedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    INotificationAudienceResolver audience,
    ILogger<BudgetRevisedNotificationHandler> logger) : IEventHandler<BudgetRevisedV1>
{
    public const string TemplateCode = "cost.budget_revised";

    public string ModuleCode => "cost";

    public async Task HandleAsync(
        EventEnvelope<BudgetRevisedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null)
        {
            return;
        }

        await BudgetNotificationAudience.SendAsync(
            scopeFactory, tenantSetter, audience, logger, envelope.TenantId,
            TemplateCode,
            payload.ProjectId,
            $"cost.budget/{payload.BudgetId}",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["version"] = payload.Version,
                ["previousVersion"] = payload.PreviousVersion,
                ["amount"] = payload.TotalAmount,
                ["currency"] = payload.Currency
            },
            cancellationToken).ConfigureAwait(false);
    }
}

internal static class BudgetNotificationAudience
{
    public static async Task SendAsync(
        IServiceScopeFactory scopeFactory,
        ITenantSetter tenantSetter,
        INotificationAudienceResolver audience,
        ILogger logger,
        Guid tenantId,
        string templateCode,
        Guid projectId,
        string entityKey,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken)
    {
        var users = await audience
            .ResolveUsersWithPermissionAsync(tenantId, CostPermissions.BudgetView, cancellationToken)
            .ConfigureAwait(false);

        if (users.Count == 0)
        {
            return;
        }

        var entityId = ParseEntityId(entityKey);
        var intent = new NotificationIntent(
            IntentId: Guid.CreateVersion7(),
            TemplateCode: templateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: parameters,
            Link: entityId is { } budgetId
                ? $"/cost/budgets?budgetId={budgetId}"
                : "/cost/budgets",
            EntityType: "budget",
            EntityId: entityId,
            ProjectId: projectId,
            ModuleCode: "cost");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, tenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }

    private static Guid? ParseEntityId(string entityKey)
    {
        var index = entityKey.LastIndexOf('/');
        return index >= 0 && Guid.TryParse(entityKey[(index + 1)..], out var id) ? id : null;
    }
}
