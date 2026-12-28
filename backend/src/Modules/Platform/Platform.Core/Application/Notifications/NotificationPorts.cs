namespace Construction.Platform.Core.Application.Notifications;

public sealed record NotificationRecipient(
    Guid UserId,
    string Locale = "ar",
    string? Email = null);

public sealed record NotificationIntent(
    Guid IntentId,
    string TemplateCode,
    IReadOnlyList<NotificationRecipient> Recipients,
    IReadOnlyDictionary<string, object?> Parameters,
    string? Link = null,
    string? EntityType = null,
    Guid? EntityId = null,
    Guid? ProjectId = null,
    string Priority = "normal",
    string? DedupeKey = null,
    string? ModuleCode = null);

/// <summary>
/// PLT-209 §6.3 outcome of one enqueue call. <see cref="Accepted"/> means the intent was accepted
/// for asynchronous processing; it never means delivered.
/// </summary>
public enum NotificationOutcome
{
    Accepted = 0,
    Created = 1,
    Duplicate = 2,
    Suppressed = 3,
    Invalid = 4,
    Failed = 5
}

/// <summary>One per-recipient failure with a stable class for retry classification (§13).</summary>
public sealed record NotificationFailure(
    Guid? RecipientId,
    string Code,
    string ErrorClass,
    bool Permanent);

/// <summary>Result of an enqueue call. Accepted never means sent or delivered (§11.3).</summary>
public sealed record NotificationResult(
    NotificationOutcome Outcome,
    int Created,
    int Duplicates,
    int Suppressed,
    IReadOnlyList<NotificationFailure> Failures)
{
    public bool IsFailure =>
        Outcome is NotificationOutcome.Invalid or NotificationOutcome.Failed;

    public bool HasTransientFailure =>
        Failures.Any(failure => !failure.Permanent);

    public static NotificationResult Invalid(string code, string errorClass) =>
        new(NotificationOutcome.Invalid, 0, 0, 0,
            [new NotificationFailure(null, code, errorClass, Permanent: true)]);

    public static NotificationResult Failed(string code, string errorClass, bool permanent = true) =>
        new(NotificationOutcome.Failed, 0, 0, 0,
            [new NotificationFailure(null, code, errorClass, permanent)]);
}

/// <summary>
/// Producer-facing intent port. Producer modules never know provider details and never choose
/// recipients from untrusted input.
/// </summary>
public interface INotificationSender
{
    Task<NotificationResult> EnqueueAsync(
        NotificationIntent intent,
        CancellationToken cancellationToken = default);
}

public sealed record EmailMessage(string To, string Subject, string HtmlBody, string? PlainTextBody);

public sealed record EmailSendResult(bool Accepted, string? ProviderMessageId, string? ErrorClass);

/// <summary>
/// Provider-neutral email adapter. Delivery is <b>at-least-once</b>: a crash after the provider
/// accepts a message but before the delivery row is marked sent can resend it unless the provider
/// supports idempotency keys.
/// </summary>
public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>Resolves a recipient's email and locale; the real implementation depends on PLT-105.</summary>
public interface INotificationRecipientResolver
{
    Task<NotificationRecipient?> ResolveAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Resolves the audience of an event inside one tenant from an approved authorization rule, so a
/// handler never invents role names or recipient lists (PLT-209 §7).
/// </summary>
public interface INotificationAudienceResolver
{
    Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
        Guid tenantId,
        string permissionCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
        Guid tenantId,
        string permissionCode,
        Guid? projectId,
        CancellationToken cancellationToken = default) =>
        ResolveUsersWithPermissionAsync(tenantId, permissionCode, cancellationToken);
}

public interface INotificationDispatcher
{
    Task<int> DispatchAsync(int batchSize, CancellationToken cancellationToken = default);
}

/// <summary>Inbox and preference operations for the notification endpoints (PLT-209).</summary>
public interface INotificationReader
{
    Task<IReadOnlyList<Construction.Platform.Contracts.NotificationDto>> InboxAsync(
        Guid userId,
        bool unreadOnly,
        bool includeArchived,
        DateTimeOffset? cursorCreatedAt,
        Guid? cursorId,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<long> UnreadCountAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Construction.Kernel.Result<Construction.Platform.Contracts.NotificationDto>> MarkReadAsync(
        Guid notificationId,
        Guid userId,
        bool archive,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Construction.Platform.Contracts.NotificationPreferenceDto>> GetPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Construction.Kernel.Result<Construction.Platform.Contracts.NotificationPreferenceDto>> UpsertPreferenceAsync(
        Guid userId,
        Construction.Platform.Contracts.UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken = default);

    Task<Construction.Kernel.Result<IReadOnlyList<Construction.Platform.Contracts.NotificationPreferenceDto>>> UpdateQuietHoursAsync(
        Guid userId,
        Construction.Platform.Contracts.UpdateQuietHoursRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Construction.Platform.Contracts.NotificationTemplateDto>> ListTemplatesAsync(
        CancellationToken cancellationToken = default);

    Task<Construction.Kernel.Result<Construction.Platform.Contracts.NotificationTemplateDto>> UpdateTemplateAsync(
        Guid templateId,
        Construction.Platform.Contracts.UpdateNotificationTemplateRequest request,
        CancellationToken cancellationToken = default);
}
