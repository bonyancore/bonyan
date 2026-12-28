namespace Construction.Platform.Contracts;

public sealed record NotificationDto(
    Guid Id,
    string TemplateCode,
    string Category,
    string Title,
    string Body,
    string? Link,
    string Priority,
    bool IsRead,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    string? EntityType = null,
    Guid? EntityId = null,
    Guid? ProjectId = null,
    string? ModuleCode = null);

public sealed record NotificationPreferenceDto(
    string Category,
    string Channel,
    bool Enabled,
    string DigestMode,
    TimeOnly? QuietHoursFrom,
    TimeOnly? QuietHoursTo);

public sealed record UpdateNotificationPreferenceRequest(
    string Category,
    string Channel,
    bool Enabled,
    string DigestMode,
    TimeOnly? QuietHoursFrom,
    TimeOnly? QuietHoursTo);

public sealed record UpdateNotificationTemplateRequest(
    string? Subject,
    string Body,
    string? Status);

public sealed record UpdateQuietHoursRequest(
    TimeOnly? QuietHoursFrom,
    TimeOnly? QuietHoursTo,
    IReadOnlyList<string>? Categories = null);

public sealed record NotificationTemplateDto(
    Guid Id,
    string Code,
    string Locale,
    string Channel,
    int Version,
    string Status,
    string? Subject,
    string Body,
    string Category,
    bool IsMandatory);
