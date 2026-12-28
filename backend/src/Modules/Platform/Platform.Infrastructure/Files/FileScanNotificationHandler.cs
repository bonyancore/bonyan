using System.Security.Cryptography;
using System.Text;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Durable outbox event written atomically in the same transaction as the file scan state
/// transition (<c>available</c> or <c>quarantined</c>) so notification delivery survives transient
/// failures and retries idempotently.
/// </summary>
public sealed record FileScanOutcomeEvent(
    Guid TenantId,
    Guid FileId,
    string OriginalName,
    Guid UploadedBy,
    Guid? ProjectId,
    string Outcome,
    string? QuarantineReason,
    DateTimeOffset OccurredAt)
{
    public const string EventTypeName = "platform.file.scanned.v1";
}

/// <summary>
/// Outbox consumer that delivers <c>file.available</c> and <c>file.quarantined</c> notifications
/// with deterministic intent IDs and project-aware recipient resolution.
/// </summary>
public sealed class FileScanNotificationHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<FileScanNotificationHandler> logger) : IEventHandler<FileScanOutcomeEvent>
{
    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<FileScanOutcomeEvent> envelope,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var evt = envelope.Payload ?? throw new InvalidOperationException("FileScanOutcomeEvent payload is required.");

        var quarantined = string.Equals(evt.Outcome, "quarantined", StringComparison.Ordinal);
        var templateCode = quarantined ? "file.quarantined" : "file.available";

        await using var scope = scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        var audience = scope.ServiceProvider.GetRequiredService<INotificationAudienceResolver>();
        var recipientResolver = scope.ServiceProvider.GetRequiredService<INotificationRecipientResolver>();

        var recipientIds = new HashSet<Guid>();
        if (evt.UploadedBy != Guid.Empty)
        {
            recipientIds.Add(evt.UploadedBy);
        }
        if (quarantined)
        {
            var managers = await audience
                .ResolveUsersWithPermissionAsync(evt.TenantId, "platform.file.manage", evt.ProjectId, cancellationToken)
                .ConfigureAwait(false);
            foreach (var managerId in managers)
            {
                if (managerId != Guid.Empty)
                {
                    recipientIds.Add(managerId);
                }
            }
        }

        if (recipientIds.Count == 0)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(
                    "No eligible recipients for file scan outcome {Outcome} on file {FileId} in tenant {TenantId}.",
                    evt.Outcome,
                    evt.FileId,
                    evt.TenantId);
            }
            return;
        }

        var recipients = new List<NotificationRecipient>(recipientIds.Count);
        foreach (var recipientId in recipientIds)
        {
            var resolved = await recipientResolver
                .ResolveAsync(evt.TenantId, recipientId, cancellationToken)
                .ConfigureAwait(false);
            recipients.Add(resolved ?? new NotificationRecipient(recipientId));
        }

        if (recipients.Count == 0)
        {
            return;
        }

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["fileName"] = evt.OriginalName
        };
        if (quarantined)
        {
            parameters["reason"] = DescribeQuarantineReason(evt.QuarantineReason);
        }

        var intent = new NotificationIntent(
            IntentId: DeterministicIntentId(evt.TenantId, evt.FileId, evt.Outcome),
            TemplateCode: templateCode,
            Recipients: recipients,
            Parameters: parameters,
            Link: null,
            EntityType: "platform.file",
            EntityId: evt.FileId,
            ProjectId: evt.ProjectId,
            Priority: quarantined ? "high" : "normal",
            DedupeKey: $"{templateCode}:{evt.FileId:N}",
            ModuleCode: "platform");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory,
            tenantSetter,
            logger,
            evt.TenantId,
            intent,
            cancellationToken).ConfigureAwait(false);
    }

    public static Guid DeterministicIntentId(Guid tenantId, Guid fileId, string outcome)
    {
        var input = $"platform:file_scan:{tenantId:N}:{fileId:N}:{outcome}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash.AsSpan(0, 16));
    }

    internal static string DescribeQuarantineReason(string? reason) =>
        reason switch
        {
            null or "" => "security scan failed",
            "type_mismatch" => "file content does not match the declared type",
            "scan_unavailable" => "malware scan could not be completed",
            _ => reason
        };
}
