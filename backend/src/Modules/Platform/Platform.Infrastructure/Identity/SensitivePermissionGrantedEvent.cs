using Construction.Messaging;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Point-in-time recipient snapshot for a sensitive RBAC permission grant (Spec 01 §6.2 BR-PLT-16).
/// Carries only <see cref="UserId"/> and <see cref="Locale"/> — never email addresses, names, or other PII.
/// </summary>
public sealed record SensitiveGrantRecipientSnapshot(
    Guid UserId,
    string Locale);

/// <summary>
/// Transactional outbox integration event staged inside the RBAC <c>PlatformDbContext</c> transaction
/// whenever one or more sensitive permissions are newly granted or expanded in scope on a role.
/// <see cref="IntentId"/> is initialized from the original envelope's <c>EventId</c> so dead-letter replay
/// (which assigns a new <c>platform.outbox.id</c>) preserves notification idempotency.
/// </summary>
[EventType(EventTypeName)]
public sealed record SensitivePermissionGrantedEvent(
    Guid IntentId,
    Guid RoleId,
    string RoleCode,
    string RoleNameAr,
    string RoleNameEn,
    IReadOnlyList<string> PermissionCodes,
    IReadOnlyList<SensitiveGrantRecipientSnapshot> Recipients) : IIntegrationEvent
{
    public const string EventTypeName = "platform.rbac.sensitive_permission_granted.v1";
}
