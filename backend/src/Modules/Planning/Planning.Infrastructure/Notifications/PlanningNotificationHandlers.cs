using System.Globalization;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Events;
using Microsoft.Extensions.Logging;

namespace Construction.Planning.Infrastructure.Notifications;

internal static class PlanningNotification
{
    public const string ModuleCode = "planning";

    public static Task SendAsync(
        INotificationProducerGateway gateway,
        Guid eventId,
        Guid tenantId,
        string templateCode,
        IReadOnlyDictionary<string, object?> parameters,
        string link,
        Guid siteRequestId,
        Guid? projectId,
        string priority = "normal",
        CancellationToken cancellationToken = default)
    {
        var discriminator = eventId == Guid.Empty ? siteRequestId.ToString("N") : eventId.ToString("N");
        return gateway.EnqueueByPermissionAsync(
            new NotificationProducerRequest(
                TenantId: tenantId,
                ModuleCode: ModuleCode,
                TemplateCode: templateCode,
                Discriminator: discriminator,
                PermissionCode: PlanningPermissions.SiteRequestView,
                Parameters: parameters,
                Link: link,
                EntityType: "site_request",
                EntityId: siteRequestId,
                ProjectId: projectId is { } value && value != Guid.Empty ? value : null,
                Priority: priority,
                DedupeKey: $"{templateCode}:{siteRequestId:N}:{discriminator}"),
            cancellationToken);
    }

    public static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed class SiteRequestConfirmedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<SiteRequestConfirmedNotificationHandler> logger) : IEventHandler<SiteRequestConfirmedV1>
{
    public const string TemplateCode = "plan.site_request.confirmed";

    public string ModuleCode => PlanningNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<SiteRequestConfirmedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        var projectId = envelope.ProjectId ?? Guid.Empty;
        if (payload is null || envelope.TenantId == Guid.Empty || projectId == Guid.Empty)
        {
            logger.LogWarning("Skipping site request confirmed notification for event {EventId}.", envelope.EventId);
            return;
        }

        await PlanningNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.RequestNo,
                ["date"] = PlanningNotification.FormatDate(payload.NeededByDate)
            },
            $"/site/requests/{payload.SiteRequestId}",
            payload.SiteRequestId,
            projectId,
            priority: payload.Priority is "urgent" or "high" ? "high" : "normal",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SiteRequestCompletedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<SiteRequestCompletedNotificationHandler> logger) : IEventHandler<SiteRequestCompletedV1>
{
    public const string TemplateCode = "plan.site_request.completed";

    public string ModuleCode => PlanningNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<SiteRequestCompletedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping site request completed notification for event {EventId}.", envelope.EventId);
            return;
        }

        await PlanningNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.RequestNo
            },
            $"/site/requests/{payload.SiteRequestId}",
            payload.SiteRequestId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SiteRequestCancelledNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<SiteRequestCancelledNotificationHandler> logger) : IEventHandler<SiteRequestCancelledV1>
{
    public const string TemplateCode = "plan.site_request.cancelled";

    public string ModuleCode => PlanningNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<SiteRequestCancelledV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping site request cancelled notification for event {EventId}.", envelope.EventId);
            return;
        }

        await PlanningNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.RequestNo
            },
            $"/site/requests/{payload.SiteRequestId}",
            payload.SiteRequestId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
