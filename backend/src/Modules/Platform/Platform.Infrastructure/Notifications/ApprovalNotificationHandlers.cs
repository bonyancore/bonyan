using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure.Approvals;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// PLT-209 Phase 3: the approval events now notify the people they concern. The requested handler
/// uses the approver ids carried by the event (decision D1), and the decision handler notifies the
/// requester. Both are singleton handlers, because the outbox registry resolves them from the root
/// provider, and both create a DI scope before resolving the scoped sender.
/// </summary>
public sealed class ApprovalRequestedNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<ApprovalRequestedNotificationHandler> logger) : IEventHandler<ApprovalRequestedEventV1>
{
    public const string TemplateCode = "approval.requested";

    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<ApprovalRequestedEventV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null || payload.ApproverIds is null || payload.ApproverIds.Count == 0)
        {
            return;
        }

        var recipients = payload.ApproverIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(id => new NotificationRecipient(id))
            .ToArray();

        if (recipients.Length == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: envelope.EventId,
            TemplateCode: TemplateCode,
            Recipients: recipients,
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["recordType"] = payload.RecordType,
                ["recordNumber"] = payload.RecordNumber,
                ["amount"] = payload.Amount,
                ["currency"] = payload.Currency
            },
            Link: $"/system/approvals/instances/{payload.Id}",
            EntityType: "approval_instance",
            EntityId: payload.Id,
            ProjectId: envelope.ProjectId,
            Priority: "high",
            ModuleCode: "platform");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, envelope.TenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Notifies the requester that the approval was approved or rejected.</summary>
public sealed class ApprovalDecisionNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<ApprovalDecisionNotificationHandler> logger) : IEventHandler<ApprovalOutcomeEvent>
{
    public const string ApprovedTemplateCode = "approval.approved";
    public const string RejectedTemplateCode = "approval.rejected";

    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null || payload.RequesterId is null || payload.RequesterId == Guid.Empty)
        {
            // Older events carry no requester id: nothing to notify, and no invented recipient.
            return;
        }

        // PLT-216b: returned and cancelled outcomes are not approval decisions and must not use
        // the approved/rejected requester templates.
        if (!string.Equals(payload.Status, "approved", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(payload.Status, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var approved = string.Equals(payload.Status, "approved", StringComparison.OrdinalIgnoreCase);
        var intent = new NotificationIntent(
            IntentId: envelope.EventId,
            TemplateCode: approved ? ApprovedTemplateCode : RejectedTemplateCode,
            Recipients: [new NotificationRecipient(payload.RequesterId.Value)],
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["recordType"] = payload.RecordType,
                ["recordNumber"] = payload.RecordNumber ?? payload.RecordId.ToString(),
                ["amount"] = payload.Amount,
                ["currency"] = payload.Currency
            },
            Link: $"/system/approvals/instances/{payload.Id}",
            EntityType: "approval_instance",
            EntityId: payload.Id,
            ProjectId: envelope.ProjectId,
            Priority: "high",
            ModuleCode: "platform");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, envelope.TenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>PLT-216b: notifies approvers (or escalation approvers) about an overdue step.</summary>
public sealed class ApprovalOverdueNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<ApprovalOverdueNotificationHandler> logger) : IEventHandler<ApprovalOverdueEventV1>
{
    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<ApprovalOverdueEventV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null || payload.ApproverIds is null || payload.ApproverIds.Count == 0)
        {
            return;
        }

        var recipients = payload.ApproverIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(id => new NotificationRecipient(id))
            .ToArray();
        if (recipients.Length == 0)
        {
            return;
        }

        var templateCode = string.Equals(payload.Kind, ApprovalOverdueEventV1.EscalationKind, StringComparison.OrdinalIgnoreCase)
            ? ApprovalOverdueEventV1.EscalationTemplateCode
            : ApprovalOverdueEventV1.ReminderTemplateCode;
        var intent = new NotificationIntent(
            IntentId: envelope.EventId,
            TemplateCode: templateCode,
            Recipients: recipients,
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["recordType"] = payload.RecordType,
                ["recordNumber"] = payload.RecordNumber,
                ["amount"] = payload.Amount,
                ["currency"] = payload.Currency,
                ["overdueHours"] = payload.OverdueHours,
                ["stepOrder"] = payload.StepOrder
            },
            Link: $"/system/approvals/instances/{payload.Id}",
            EntityType: "approval_instance",
            EntityId: payload.Id,
            ProjectId: envelope.ProjectId,
            Priority: "high",
            ModuleCode: "platform");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory, tenantSetter, logger, envelope.TenantId, intent, cancellationToken)
            .ConfigureAwait(false);
    }
}
