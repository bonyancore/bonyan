using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// PLT-209 Phase 5: the three Platform events that already exist notify the people they concern.
/// Only these three are wired. User suspension and tenant provisioning events have no producer yet,
/// so no handler is written for them (follow-up with D1).
/// </summary>
public sealed class UserInvitedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<UserInvitedNotificationHandler> logger) : IEventHandler<UserInvitedEvent>
{
    public const string TemplateCode = "platform.user_invited";

    /// <summary>The permission that lets a user see tenant settings, used for tenant-wide notices.</summary>
    public const string TenantSettingsPermission = "platform.tenant.view_settings";

    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<UserInvitedEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null || payload.UserId == Guid.Empty)
        {
            return;
        }

        var roles = payload.RoleCodes is { Count: > 0 }
            ? string.Join(", ", payload.RoleCodes)
            : "-";

        var intent = new NotificationIntent(
            IntentId: envelope.EventId,
            TemplateCode: TemplateCode,
            Recipients: [new NotificationRecipient(payload.UserId)],
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["roles"] = roles
            },
            Link: "/welcome",
            EntityType: "user_invitation",
            EntityId: payload.InvitationId,
            Priority: "normal",
            ModuleCode: "platform");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, envelope.TenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Notifies the tenant's administrators that the subscription plan changed.</summary>
public sealed class TenantPlanChangedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    INotificationAudienceResolver audience,
    ILogger<TenantPlanChangedNotificationHandler> logger) : IEventHandler<PlanChangedEvent>
{
    public const string TemplateCode = "platform.tenant_plan_changed";

    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<PlanChangedEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null)
        {
            return;
        }

        var users = await audience.ResolveUsersWithPermissionAsync(
            envelope.TenantId, UserInvitedNotificationHandler.TenantSettingsPermission, cancellationToken)
            .ConfigureAwait(false);
        if (users.Count == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: envelope.EventId,
            TemplateCode: TemplateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["previousPlan"] = payload.PreviousPlanCode,
                ["newPlan"] = payload.NewPlanCode
            },
            Link: "/settings/subscription",
            EntityType: "tenant_plan",
            Priority: "high");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, envelope.TenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Notifies the tenant's administrators that a module entitlement changed.</summary>
public sealed class EntitlementChangedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    INotificationAudienceResolver audience,
    ILogger<EntitlementChangedNotificationHandler> logger) : IEventHandler<EntitlementChangedEvent>
{
    public const string TemplateCode = "platform.entitlement_changed";

    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<EntitlementChangedEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null)
        {
            return;
        }

        var users = await audience.ResolveUsersWithPermissionAsync(
            envelope.TenantId, UserInvitedNotificationHandler.TenantSettingsPermission, cancellationToken)
            .ConfigureAwait(false);
        if (users.Count == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: envelope.EventId,
            TemplateCode: TemplateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["moduleCode"] = payload.ModuleCode,
                ["newStatus"] = payload.NewStatus,
                ["previousStatus"] = string.IsNullOrWhiteSpace(payload.PreviousStatus)
                    ? "-"
                    : payload.PreviousStatus
            },
            Link: "/settings/subscription",
            EntityType: "tenant_entitlement",
            Priority: "normal",
            ModuleCode: "platform");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, envelope.TenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}
