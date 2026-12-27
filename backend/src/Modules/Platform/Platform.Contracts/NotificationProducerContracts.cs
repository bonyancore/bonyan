namespace Construction.Platform.Contracts;

/// <summary>
/// Producer request for an audience-based notification. The Platform module resolves the
/// recipients from tenant RBAC and enqueues one idempotent notification intent per event.
/// </summary>
public sealed record NotificationProducerRequest(
    Guid TenantId,
    string ModuleCode,
    string TemplateCode,
    string Discriminator,
    string PermissionCode,
    IReadOnlyDictionary<string, object?> Parameters,
    string Link,
    string EntityType,
    Guid EntityId,
    Guid? ProjectId,
    string Priority = "normal",
    string? DedupeKey = null);

public interface INotificationProducerGateway
{
    Task EnqueueByPermissionAsync(
        NotificationProducerRequest request,
        CancellationToken cancellationToken = default);
}
