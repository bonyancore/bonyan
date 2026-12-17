using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Cash.Infrastructure.Outbox;

/// <summary>
/// PLT-209 Phase 4: the two Cash events that already exist notify the tenant users who may view the
/// cash forecast. The audience is resolved from tenant RBAC, not from an invented list.
/// </summary>
public sealed class ForecastRefreshedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    INotificationAudienceResolver audience,
    ILogger<ForecastRefreshedNotificationHandler> logger) : IEventHandler<ForecastRefreshedV1>
{
    public const string TemplateCode = "cash.forecast_refreshed";

    public string ModuleCode => "cash";

    public async Task HandleAsync(
        EventEnvelope<ForecastRefreshedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null)
        {
            return;
        }

        await CashNotificationAudience.SendAsync(
            scopeFactory, tenantSetter, audience, logger, envelope.TenantId,
            TemplateCode,
            payload.ProjectId,
            "/cash/forecast",
            "normal",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["startWeek"] = payload.StartWeek,
                ["weeks"] = payload.Weeks,
                ["lowestBalance"] = payload.LowestBalance,
                ["deficitWeeks"] = payload.DeficitWeeks
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>A shortfall is urgent: it is delivered with high priority, which bypasses quiet hours.</summary>
public sealed class ShortfallDetectedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    INotificationAudienceResolver audience,
    ILogger<ShortfallDetectedNotificationHandler> logger) : IEventHandler<ShortfallDetectedV1>
{
    public const string TemplateCode = "cash.shortfall_detected";

    public string ModuleCode => "cash";

    public async Task HandleAsync(
        EventEnvelope<ShortfallDetectedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null)
        {
            return;
        }

        await CashNotificationAudience.SendAsync(
            scopeFactory, tenantSetter, audience, logger, envelope.TenantId,
            TemplateCode,
            payload.ProjectId,
            "/cash/forecast",
            "high",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["firstShortfallWeek"] = payload.FirstShortfallWeek,
                ["shortfallWeekCount"] = payload.ShortfallWeekCount,
                ["lowestBalance"] = payload.LowestBalance,
                ["floorAmount"] = payload.FloorAmount
            },
            cancellationToken).ConfigureAwait(false);
    }
}

internal static class CashNotificationAudience
{
    public static async Task SendAsync(
        IServiceScopeFactory scopeFactory,
        ITenantSetter tenantSetter,
        INotificationAudienceResolver audience,
        ILogger logger,
        Guid tenantId,
        string templateCode,
        Guid projectId,
        string link,
        string priority,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken)
    {
        var users = await audience
            .ResolveUsersWithPermissionAsync(tenantId, CashPermissions.ForecastView, cancellationToken)
            .ConfigureAwait(false);

        if (users.Count == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: Guid.CreateVersion7(),
            TemplateCode: templateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: parameters,
            Link: link,
            EntityType: "cash_forecast",
            EntityId: null,
            ProjectId: projectId,
            Priority: priority,
            ModuleCode: "cash");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, tenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}
