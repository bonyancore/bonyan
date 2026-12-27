using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Outbox event handler for <see cref="SensitivePermissionGrantedEvent"/> (Spec 01 §6.2 BR-PLT-16 &amp; §11).
/// Registered as a singleton to match root-provider resolution in <c>CompositeOutboxConsumerRegistry</c>;
/// creates an async DI scope per invocation before resolving scoped <see cref="INotificationSender"/>.
/// </summary>
public sealed class SensitivePermissionGrantedNotificationHandler : IEventHandler<SensitivePermissionGrantedEvent>
{
    public const string TemplateCode = "PLT.SECURITY.SENSITIVE_GRANT";
    public const string EntityTypeRole = "role";
    public const string PriorityHigh = "high";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITenantSetter _tenantSetter;
    private readonly ILogger<SensitivePermissionGrantedNotificationHandler> _logger;

    public SensitivePermissionGrantedNotificationHandler(
        IServiceScopeFactory scopeFactory,
        ITenantSetter tenantSetter,
        ILogger<SensitivePermissionGrantedNotificationHandler> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _tenantSetter = tenantSetter ?? throw new ArgumentNullException(nameof(tenantSetter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string ModuleCode => "platform";

    public async Task HandleAsync(
        EventEnvelope<SensitivePermissionGrantedEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var payload = envelope.Payload;
        if (payload is null ||
            payload.Recipients is null ||
            payload.Recipients.Count == 0 ||
            payload.PermissionCodes is null ||
            payload.PermissionCodes.Count == 0)
        {
            return;
        }

        if (envelope.TenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Cannot enqueue sensitive grant notification without a valid TenantId.");
        }

        if (payload.IntentId == Guid.Empty)
        {
            throw new InvalidOperationException("SensitivePermissionGrantedEvent requires a non-empty stable IntentId.");
        }

        var recipients = payload.Recipients
            .Where(r => r is not null && r.UserId != Guid.Empty)
            .DistinctBy(r => r.UserId)
            .Select(r => new NotificationRecipient(
                UserId: r.UserId,
                Locale: NormalizeLocale(r.Locale),
                Email: null))
            .ToArray();

        if (recipients.Length == 0)
        {
            return;
        }

        var cleanedPermissions = payload.PermissionCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        if (cleanedPermissions.Length == 0)
        {
            return;
        }

        // Propagate and pin the outbox message's tenant scope across the async DI scope and notification call.
        using var tenantScope = _tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        await using var scope = _scopeFactory.CreateAsyncScope();

        var ambientTenant = scope.ServiceProvider.GetService<ITenantContext>();
        if (ambientTenant is not null && (!ambientTenant.HasTenant || ambientTenant.Current.Value != envelope.TenantId))
        {
            throw new InvalidOperationException(
                "Ambient ITenantContext in notification handler scope does not match the event TenantId.");
        }

        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["permission"] = string.Join(", ", cleanedPermissions),
            ["roleName"] = ResolveRoleDisplayName(payload, recipients)
        };

        var intent = new NotificationIntent(
            IntentId: payload.IntentId,
            TemplateCode: TemplateCode,
            Recipients: recipients,
            Parameters: parameters,
            Link: payload.RoleId != Guid.Empty ? $"/system/roles?roleId={payload.RoleId}" : null,
            EntityType: EntityTypeRole,
            EntityId: payload.RoleId,
            ProjectId: null,
            Priority: PriorityHigh,
            DedupeKey: null,
            ModuleCode: "platform");

        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();
        var result = await sender.EnqueueAsync(intent, cancellationToken).ConfigureAwait(false);

        // PLT-209 §13: a transient failure goes back to the outbox for retry. A permanent failure
        // (missing template, invalid payload) is logged once and never retried.
        if (result.HasTransientFailure)
        {
            throw new InvalidOperationException(
                $"Notification enqueue failed for template '{TemplateCode}': " +
                string.Join(", ", result.Failures.Select(failure => failure.ErrorClass)));
        }

        if (result.IsFailure)
        {
            _logger.LogError(
                "Notification enqueue classified as {Outcome} for template {TemplateCode}: {Failures}",
                result.Outcome,
                TemplateCode,
                string.Join(", ", result.Failures.Select(failure => failure.ErrorClass)));
        }
    }

    private static string NormalizeLocale(string? locale) =>
        string.Equals(locale?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";

    private static string ResolveRoleDisplayName(
        SensitivePermissionGrantedEvent payload,
        IReadOnlyList<NotificationRecipient> recipients)
    {
        var nameAr = string.IsNullOrWhiteSpace(payload.RoleNameAr) ? null : payload.RoleNameAr.Trim();
        var nameEn = string.IsNullOrWhiteSpace(payload.RoleNameEn) ? null : payload.RoleNameEn.Trim();
        var fallback = string.IsNullOrWhiteSpace(payload.RoleCode) ? payload.RoleId.ToString() : payload.RoleCode.Trim();

        var hasAr = recipients.Any(r => string.Equals(r.Locale, "ar", StringComparison.Ordinal));
        var hasEn = recipients.Any(r => string.Equals(r.Locale, "en", StringComparison.Ordinal));

        if (hasAr && !hasEn)
        {
            return nameAr ?? nameEn ?? fallback;
        }

        if (hasEn && !hasAr)
        {
            return nameEn ?? nameAr ?? fallback;
        }

        if (nameAr is not null && nameEn is not null && !string.Equals(nameAr, nameEn, StringComparison.Ordinal))
        {
            return $"{nameAr} / {nameEn}";
        }

        return nameAr ?? nameEn ?? fallback;
    }
}
