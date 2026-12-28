using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// PLT-209 notification service: intents are idempotent per recipient, templates are versioned and
/// locale-aware, preferences and mandatory-channel rules are applied server-side, quiet hours hold
/// non-priority email, and email delivery is at-least-once through a replaceable adapter.
/// </summary>
public sealed class PostgresNotificationService :
    INotificationSender,
    INotificationReader,
    INotificationDispatcher
{
    private static readonly string[] Channels = ["in_app", "email"];
    private static readonly string[] DigestModes = ["immediate", "daily", "off"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _connectionString;
    private readonly ITenantContext _tenantContext;
    private readonly INotificationRecipientResolver _recipients;
    private readonly IEmailSender _email;
    private readonly INotificationBroadcaster _broadcaster;
    private readonly TimeProvider _clock;
    private readonly IAuditLog? _auditLog;
    private readonly IUserContext? _userContext;

    public PostgresNotificationService(
        IConfiguration configuration,
        ITenantContext tenantContext,
        INotificationRecipientResolver recipients,
        IEmailSender email,
        INotificationBroadcaster broadcaster,
        TimeProvider? clock = null,
        IAuditLog? auditLog = null,
        IUserContext? userContext = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _recipients = recipients ?? throw new ArgumentNullException(nameof(recipients));
        _email = email ?? throw new ArgumentNullException(nameof(email));
        _broadcaster = broadcaster ?? throw new ArgumentNullException(nameof(broadcaster));
        _clock = clock ?? TimeProvider.System;
        _auditLog = auditLog;
        _userContext = userContext;
    }

    public async Task<NotificationResult> EnqueueAsync(
        NotificationIntent intent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(intent);

        if (string.IsNullOrWhiteSpace(intent.TemplateCode) || intent.Recipients.Count == 0)
        {
            return NotificationResult.Invalid(
                "platform.notification_template_invalid",
                "invalid_template");
        }

        var link = NotificationRules.ValidateLink(intent.Link);
        if (link.IsFailure)
        {
            return NotificationResult.Invalid(link.Error.Code, "invalid_payload");
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var parameters = new Dictionary<string, object?>(intent.Parameters, StringComparer.Ordinal);
        var preferences = await LoadPreferencesAsync(connection, transaction, cancellationToken).ConfigureAwait(false);

        var failures = new List<NotificationFailure>();
        var created = 0;
        var duplicates = 0;
        var suppressed = 0;
        var createdRecipients = new List<Guid>();

        foreach (var recipient in intent.Recipients.DistinctBy(r => r.UserId))
        {
            if (intent.DedupeKey is not null &&
                await ApplyDedupeAsync(
                    connection, transaction, recipient.UserId, intent.DedupeKey, now, cancellationToken)
                    .ConfigureAwait(false))
            {
                duplicates++;
                continue;
            }

            var template = await LoadTemplateAsync(
                connection, transaction, intent.TemplateCode, recipient.Locale, "in_app", cancellationToken)
                .ConfigureAwait(false);

            if (template is null)
            {
                // PLT-209 §8.4: never render a malformed message. A missing template is reported as a
                // permanent failure instead of a silent skip, and the worker must not retry it.
                failures.Add(new NotificationFailure(
                    recipient.UserId,
                    "platform.notification_template_missing",
                    "missing_template",
                    Permanent: true));
                continue;
            }

            var missing = NotificationRules.MissingParameters(
                ExtractPlaceholders(template.Subject + " " + template.Body), parameters);

            if (missing.Count > 0)
            {
                failures.Add(new NotificationFailure(
                    recipient.UserId,
                    "platform.notification_param_invalid",
                    "invalid_parameters",
                    Permanent: true));
                continue;
            }

            var title = NotificationRules.Render(
                template.Subject ?? intent.TemplateCode, parameters, html: false);
            var body = NotificationRules.Render(template.Body, parameters, html: false);

            var notificationId = await InsertNotificationAsync(
                connection, transaction, tenantId, intent, recipient, template, title, body,
                link.Value, parameters, cancellationToken).ConfigureAwait(false);

            if (notificationId is null)
            {
                duplicates++;
                continue;
            }

            created++;
            createdRecipients.Add(recipient.UserId);

            await InsertInAppDeliveryAsync(connection, transaction, tenantId, notificationId.Value, now, cancellationToken)
                .ConfigureAwait(false);

            if (await InsertEmailDeliveryAsync(
                    connection, transaction, tenantId, notificationId.Value, intent, template,
                    recipient, preferences, now, cancellationToken).ConfigureAwait(false))
            {
                suppressed++;
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        if (createdRecipients.Count > 0)
        {
            var ping = new NotificationPing(now);
            foreach (var recipientId in createdRecipients.Distinct())
            {
                await _broadcaster.PublishAsync(tenantId, recipientId, ping, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        var outcome = created > 0
            ? NotificationOutcome.Created
            : duplicates > 0
                ? NotificationOutcome.Duplicate
                : suppressed > 0
                    ? NotificationOutcome.Suppressed
                    : NotificationOutcome.Failed;

        return new NotificationResult(outcome, created, duplicates, suppressed, failures);
    }

    public async Task<int> DispatchAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var queued = new List<QueuedEmail>();
        await using (var claim = Command(connection, transaction, """
            SELECT d.id, d.notification_id, d.attempts, n.title, n.body, n.recipient_id
            FROM platform.notification_deliveries d
            JOIN platform.notifications n ON n.id = d.notification_id
            WHERE d.channel = 'email' AND d.status = 'queued'
              AND (d.next_attempt_at IS NULL OR d.next_attempt_at <= now())
            ORDER BY d.next_attempt_at NULLS FIRST
            FOR UPDATE OF d SKIP LOCKED
            LIMIT @batch;
            """))
        {
            Add(claim, "batch", batchSize);
            await using var reader = await claim.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                queued.Add(new QueuedEmail(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetGuid(5)));
            }
        }

        var sent = 0;
        foreach (var item in queued)
        {
            var recipient = await _recipients.ResolveAsync(tenantId, item.RecipientId, cancellationToken)
                .ConfigureAwait(false);

            EmailSendResult result;
            if (recipient?.Email is null)
            {
                result = new EmailSendResult(false, null, "recipient_not_found");
            }
            else
            {
                result = await _email.SendAsync(
                    new EmailMessage(
                        recipient.Email,
                        item.Title,
                        item.Body,
                        item.Body),
                    cancellationToken).ConfigureAwait(false);
            }

            if (result.Accepted)
            {
                await using var done = Command(connection, transaction, """
                    UPDATE platform.notification_deliveries
                    SET status = 'sent', attempts = attempts + 1, sent_at = now(),
                        provider_message_id = @providerId, error_class = NULL
                    WHERE id = @id;
                    """);
                Add(done, "providerId", (object?)result.ProviderMessageId ?? DBNull.Value);
                Add(done, "id", item.DeliveryId);
                await done.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                sent++;
            }
            else
            {
                var permanent = NotificationRules.IsPermanentFailure(result.ErrorClass);
                var (delay, terminal) = NotificationRules.RetrySchedule(item.Attempts + 1);
                var stop = terminal || permanent;
                await using var failed = Command(connection, transaction, """
                    UPDATE platform.notification_deliveries
                    SET status = @status,
                        attempts = attempts + 1,
                        next_attempt_at = @nextAttempt,
                        error_class = @errorClass
                    WHERE id = @id;
                    """);
                Add(failed, "status", stop ? "failed" : "queued");
                Add(failed, "nextAttempt", stop ? DBNull.Value : _clock.GetUtcNow() + delay);
                Add(failed, "errorClass", (object?)result.ErrorClass ?? "send_failed");
                Add(failed, "id", item.DeliveryId);
                await failed.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return sent;
    }

    public async Task<IReadOnlyList<NotificationDto>> InboxAsync(
        Guid userId,
        bool unreadOnly,
        bool includeArchived,
        DateTimeOffset? cursorCreatedAt,
        Guid? cursorId,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var permissions = await LoadActivePermissionsAsync(connection, transaction, tenantId, userId, cancellationToken)
            .ConfigureAwait(false);
        var blockedTemplates = NotificationAuthorizationPolicy.GetBlockedTemplateCodes(permissions);
        var hasViewAllProjects = permissions.Contains("platform.project.view_all");

        await using var command = Command(connection, transaction, """
            SELECT id, template_code, category, title, body, link, priority, read_at, archived_at, created_at,
                   entity_type, entity_id, project_id, module_code
            FROM platform.notifications n
            WHERE n.recipient_id = @userId
              AND (@unreadOnly = false OR n.read_at IS NULL)
              AND (@includeArchived = true OR n.archived_at IS NULL)
              AND (CAST(@cursorAt AS timestamptz) IS NULL OR (n.created_at, n.id) < (CAST(@cursorAt AS timestamptz), CAST(@cursorId AS uuid)))
              AND (cardinality(@blockedTemplates) = 0 OR NOT (n.template_code = ANY(@blockedTemplates)))
              AND (
                  n.project_id IS NULL
                  OR @hasViewAllProjects = true
                  OR EXISTS (
                      SELECT 1
                      FROM platform.project_members pm
                      WHERE pm.tenant_id = n.tenant_id
                        AND pm.project_id = n.project_id
                        AND pm.user_id = @userId
                        AND (pm.ended_on IS NULL OR pm.ended_on >= current_date)
                  )
              )
            ORDER BY n.created_at DESC, n.id DESC
            LIMIT @limit;
            """);
        Add(command, "userId", userId);
        Add(command, "unreadOnly", unreadOnly);
        Add(command, "includeArchived", includeArchived);
        Add(command, "cursorAt", (object?)cursorCreatedAt ?? DBNull.Value);
        Add(command, "cursorId", (object?)cursorId ?? DBNull.Value);
        Add(command, "blockedTemplates", blockedTemplates);
        Add(command, "hasViewAllProjects", hasViewAllProjects);
        Add(command, "limit", pageSize + 1);

        var items = new List<NotificationDto>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(ReadNotification(reader));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return items;
    }

    public async Task<long> UnreadCountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var permissions = await LoadActivePermissionsAsync(connection, transaction, tenantId, userId, cancellationToken)
            .ConfigureAwait(false);
        var blockedTemplates = NotificationAuthorizationPolicy.GetBlockedTemplateCodes(permissions);
        var hasViewAllProjects = permissions.Contains("platform.project.view_all");

        await using var command = Command(connection, transaction, """
            SELECT COUNT(*) FROM platform.notifications n
            WHERE n.recipient_id = @userId
              AND n.read_at IS NULL
              AND n.archived_at IS NULL
              AND (cardinality(@blockedTemplates) = 0 OR NOT (n.template_code = ANY(@blockedTemplates)))
              AND (
                  n.project_id IS NULL
                  OR @hasViewAllProjects = true
                  OR EXISTS (
                      SELECT 1
                      FROM platform.project_members pm
                      WHERE pm.tenant_id = n.tenant_id
                        AND pm.project_id = n.project_id
                        AND pm.user_id = @userId
                        AND (pm.ended_on IS NULL OR pm.ended_on >= current_date)
                  )
              );
            """);
        Add(command, "userId", userId);
        Add(command, "blockedTemplates", blockedTemplates);
        Add(command, "hasViewAllProjects", hasViewAllProjects);
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    public async Task<Result<NotificationDto>> MarkReadAsync(
        Guid notificationId,
        Guid userId,
        bool archive,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var permissions = await LoadActivePermissionsAsync(connection, transaction, tenantId, userId, cancellationToken)
            .ConfigureAwait(false);
        var blockedTemplates = NotificationAuthorizationPolicy.GetBlockedTemplateCodes(permissions);
        var hasViewAllProjects = permissions.Contains("platform.project.view_all");

        await using var command = Command(connection, transaction, """
            UPDATE platform.notifications n
            SET read_at = COALESCE(n.read_at, now()),
                archived_at = CASE WHEN @archive THEN now() ELSE n.archived_at END
            WHERE n.id = @id
              AND n.recipient_id = @userId
              AND (cardinality(@blockedTemplates) = 0 OR NOT (n.template_code = ANY(@blockedTemplates)))
              AND (
                  n.project_id IS NULL
                  OR @hasViewAllProjects = true
                  OR EXISTS (
                      SELECT 1
                      FROM platform.project_members pm
                      WHERE pm.tenant_id = n.tenant_id
                        AND pm.project_id = n.project_id
                        AND pm.user_id = @userId
                        AND (pm.ended_on IS NULL OR pm.ended_on >= current_date)
                  )
              )
            RETURNING n.id, n.template_code, n.category, n.title, n.body, n.link, n.priority, n.read_at, n.archived_at, n.created_at,
                      n.entity_type, n.entity_id, n.project_id, n.module_code;
            """);
        Add(command, "id", notificationId);
        Add(command, "userId", userId);
        Add(command, "archive", archive);
        Add(command, "blockedTemplates", blockedTemplates);
        Add(command, "hasViewAllProjects", hasViewAllProjects);

        NotificationDto? updated = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                updated = ReadNotification(reader);
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return updated is null
            ? Result.Failure<NotificationDto>(Error.NotFound(
                "platform.notification_not_found", "The notification was not found."))
            : Result.Success(updated);
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var permissions = await LoadActivePermissionsAsync(connection, transaction, tenantId, userId, cancellationToken)
            .ConfigureAwait(false);
        var blockedTemplates = NotificationAuthorizationPolicy.GetBlockedTemplateCodes(permissions);
        var hasViewAllProjects = permissions.Contains("platform.project.view_all");

        await using var command = Command(connection, transaction, """
            UPDATE platform.notifications n SET read_at = now()
            WHERE n.recipient_id = @userId
              AND n.read_at IS NULL
              AND (cardinality(@blockedTemplates) = 0 OR NOT (n.template_code = ANY(@blockedTemplates)))
              AND (
                  n.project_id IS NULL
                  OR @hasViewAllProjects = true
                  OR EXISTS (
                      SELECT 1
                      FROM platform.project_members pm
                      WHERE pm.tenant_id = n.tenant_id
                        AND pm.project_id = n.project_id
                        AND pm.user_id = @userId
                        AND (pm.ended_on IS NULL OR pm.ended_on >= current_date)
                  )
              );
            """);
        Add(command, "userId", userId);
        Add(command, "blockedTemplates", blockedTemplates);
        Add(command, "hasViewAllProjects", hasViewAllProjects);
        var updated = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<IReadOnlyList<NotificationPreferenceDto>> GetPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        await using var command = Command(connection, transaction, """
            SELECT category, channel, enabled, digest_mode, quiet_hours_from, quiet_hours_to
            FROM platform.notification_preferences
            WHERE user_id = @userId
            ORDER BY category, channel;
            """);
        Add(command, "userId", userId);

        var items = new List<NotificationPreferenceDto>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(new NotificationPreferenceDto(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetBoolean(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetFieldValue<TimeOnly>(4),
                    reader.IsDBNull(5) ? null : reader.GetFieldValue<TimeOnly>(5)));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return items;
    }

    public async Task<Result<NotificationPreferenceDto>> UpsertPreferenceAsync(
        Guid userId,
        UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Category) ||
            !Channels.Contains(request.Channel, StringComparer.Ordinal) ||
            !DigestModes.Contains(request.DigestMode, StringComparer.Ordinal))
        {
            return Result.Failure<NotificationPreferenceDto>(Error.Validation(
                "platform.notification_preference_invalid",
                "Unknown category, channel or digest mode."));
        }

        if (request.QuietHoursFrom.HasValue != request.QuietHoursTo.HasValue)
        {
            return Result.Failure<NotificationPreferenceDto>(Error.Validation(
                "platform.notification_preference_invalid",
                "Both quiet-hours endpoints must be supplied together."));
        }

        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        await using var command = Command(connection, transaction, """
            INSERT INTO platform.notification_preferences
                (id, tenant_id, user_id, category, channel, enabled, digest_mode,
                 quiet_hours_from, quiet_hours_to, updated_at)
            VALUES
                (@id, @tenantId, @userId, @category, @channel, @enabled, @digestMode,
                 @quietFrom, @quietTo, now())
            ON CONFLICT (tenant_id, user_id, category, channel) DO UPDATE
            SET enabled = EXCLUDED.enabled,
                digest_mode = EXCLUDED.digest_mode,
                quiet_hours_from = EXCLUDED.quiet_hours_from,
                quiet_hours_to = EXCLUDED.quiet_hours_to,
                updated_at = now();
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "userId", userId);
        Add(command, "category", request.Category);
        Add(command, "channel", request.Channel);
        Add(command, "enabled", request.Enabled);
        Add(command, "digestMode", request.DigestMode);
        Add(command, "quietFrom", (object?)request.QuietHoursFrom ?? DBNull.Value);
        Add(command, "quietTo", (object?)request.QuietHoursTo ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(new NotificationPreferenceDto(
            request.Category,
            request.Channel,
            request.Enabled,
            request.DigestMode,
            request.QuietHoursFrom,
            request.QuietHoursTo));
    }

    public async Task<Result<IReadOnlyList<NotificationPreferenceDto>>> UpdateQuietHoursAsync(
        Guid userId,
        UpdateQuietHoursRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.QuietHoursFrom.HasValue != request.QuietHoursTo.HasValue)
        {
            return Result.Failure<IReadOnlyList<NotificationPreferenceDto>>(Error.Validation(
                "platform.notification_preference_invalid",
                "Both quiet-hours endpoints must be supplied together."));
        }

        var categories = (request.Categories is { Count: > 0 }
                ? request.Categories
                : ["approval", "security", "system", "procurement"])
            .Select(c => c?.Trim())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (categories.Length == 0 || categories.Any(c => !NotificationRules.IsKnownCategory(c)))
        {
            return Result.Failure<IReadOnlyList<NotificationPreferenceDto>>(Error.Validation(
                "platform.notification_preference_invalid",
                "All categories must be supported notification categories."));
        }

        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        foreach (var category in categories)
        {
            var isMandatory = NotificationRules.IsMandatory(category);
            foreach (var channel in Channels)
            {
                var defaultEnabled = channel == "in_app" || isMandatory;
                var defaultDigest = channel == "email" && !defaultEnabled ? "off" : "immediate";

                await using var command = Command(connection, transaction, """
                    INSERT INTO platform.notification_preferences
                        (id, tenant_id, user_id, category, channel, enabled, digest_mode,
                         quiet_hours_from, quiet_hours_to, updated_at)
                    VALUES
                        (@id, @tenantId, @userId, @category, @channel, @enabled, @digestMode,
                         @quietFrom, @quietTo, now())
                    ON CONFLICT (tenant_id, user_id, category, channel) DO UPDATE
                    SET quiet_hours_from = EXCLUDED.quiet_hours_from,
                        quiet_hours_to = EXCLUDED.quiet_hours_to,
                        updated_at = now();
                    """);
                Add(command, "id", Guid.CreateVersion7());
                Add(command, "tenantId", tenantId);
                Add(command, "userId", userId);
                Add(command, "category", category!);
                Add(command, "channel", channel);
                Add(command, "enabled", defaultEnabled);
                Add(command, "digestMode", defaultDigest);
                Add(command, "quietFrom", (object?)request.QuietHoursFrom ?? DBNull.Value);
                Add(command, "quietTo", (object?)request.QuietHoursTo ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        var items = new List<NotificationPreferenceDto>();
        await using (var select = Command(connection, transaction, """
            SELECT category, channel, enabled, digest_mode, quiet_hours_from, quiet_hours_to
            FROM platform.notification_preferences
            WHERE user_id = @userId
            ORDER BY category, channel;
            """))
        {
            Add(select, "userId", userId);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(new NotificationPreferenceDto(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetBoolean(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetFieldValue<TimeOnly>(4),
                    reader.IsDBNull(5) ? null : reader.GetFieldValue<TimeOnly>(5)));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<NotificationPreferenceDto>>(items);
    }

    public async Task<IReadOnlyList<NotificationTemplateDto>> ListTemplatesAsync(
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        await using var command = Command(connection, transaction, """
            SELECT id, code, locale, channel, version, status, subject, body, category, is_mandatory
            FROM platform.notification_templates
            WHERE status <> 'retired'
            ORDER BY code, locale, channel, version DESC;
            """);

        var items = new List<NotificationTemplateDto>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(new NotificationTemplateDto(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetInt32(4),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.GetString(7),
                    reader.GetString(8),
                    reader.GetBoolean(9)));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return items;
    }

    public async Task<Result<NotificationTemplateDto>> UpdateTemplateAsync(
        Guid templateId,
        UpdateNotificationTemplateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Status is not null &&
            request.Status is not ("draft" or "active" or "retired"))
        {
            return Result.Failure<NotificationTemplateDto>(Error.Validation(
                "platform.notification_template_invalid",
                "Unknown template status."));
        }

        var tenantId = CurrentTenant();

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        ExistingTemplateRow? existing = null;
        await using (var find = Command(connection, transaction, """
            SELECT id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory
            FROM platform.notification_templates
            WHERE id = @id
            FOR UPDATE;
            """))
        {
            Add(find, "id", templateId);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                existing = new ExistingTemplateRow(
                    reader.GetGuid(0),
                    reader.IsDBNull(1) ? null : reader.GetGuid(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetInt32(5),
                    reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.GetString(8),
                    reader.GetString(9),
                    reader.GetBoolean(10));
            }
        }

        if (existing is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<NotificationTemplateDto>(Error.NotFound(
                "platform.notification_template_not_found", "The notification template was not found."));
        }

        if (!NotificationTemplateParameterRegistry.TryGetAllowedParameters(existing.Code, out var allowedPlaceholders))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<NotificationTemplateDto>(Error.Validation(
                "platform.notification_template_unregistered",
                $"No parameter contract is registered for template '{existing.Code}'."));
        }

        var validation = NotificationRules.ValidateTemplateContent(
            request.Subject,
            request.Body,
            allowedPlaceholders);
        if (validation.IsFailure)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<NotificationTemplateDto>(validation.Error);
        }

        // Serialize concurrent version creation, activation, and retirement per (tenant, code, locale, channel).
        await using (var lockCmd = Command(connection, transaction,
                         "SELECT pg_advisory_xact_lock(hashtextextended(@scopeKey, 0));"))
        {
            Add(lockCmd, "scopeKey", $"notification_template:{tenantId:N}:{existing.Code}:{existing.Locale}:{existing.Channel}");
            await lockCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // Re-read the target template status under the scope lock so concurrent transitions cannot race.
        string currentStatus;
        await using (var statusCmd = Command(connection, transaction, """
            SELECT status
            FROM platform.notification_templates
            WHERE id = @id;
            """))
        {
            Add(statusCmd, "id", templateId);
            currentStatus = Convert.ToString(
                await statusCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
                CultureInfo.InvariantCulture) ?? existing.Status;
        }

        var nextStatus = request.Status ?? currentStatus;
        if (!NotificationRules.IsValidTemplateTransition(currentStatus, nextStatus))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<NotificationTemplateDto>(Error.Validation(
                "platform.notification_template_invalid_transition",
                $"Cannot transition template from '{currentStatus}' to '{nextStatus}'."));
        }

        int maxVersion;
        await using (var maxCmd = Command(connection, transaction, """
            SELECT COALESCE(MAX(version), 0)
            FROM platform.notification_templates
            WHERE tenant_id = @tenantId
              AND code = @code
              AND locale = @locale
              AND channel = @channel;
            """))
        {
            Add(maxCmd, "tenantId", tenantId);
            Add(maxCmd, "code", existing.Code);
            Add(maxCmd, "locale", existing.Locale);
            Add(maxCmd, "channel", existing.Channel);
            var scalar = await maxCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            maxVersion = scalar is null or DBNull ? 0 : Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
        }

        var nextVersion = Math.Max(existing.Version, maxVersion) + 1;

        if (string.Equals(nextStatus, "active", StringComparison.Ordinal) ||
            (string.Equals(currentStatus, "active", StringComparison.Ordinal) &&
             string.Equals(nextStatus, "retired", StringComparison.Ordinal)))
        {
            await using var retire = Command(connection, transaction, """
                UPDATE platform.notification_templates
                SET status = 'retired'
                WHERE tenant_id = @tenantId
                  AND code = @code
                  AND locale = @locale
                  AND channel = @channel
                  AND status = 'active';
                """);
            Add(retire, "tenantId", tenantId);
            Add(retire, "code", existing.Code);
            Add(retire, "locale", existing.Locale);
            Add(retire, "channel", existing.Channel);
            await retire.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var newId = Guid.CreateVersion7();
        NotificationTemplateDto created;
        try
        {
            await using var insert = Command(connection, transaction, """
                INSERT INTO platform.notification_templates
                    (id, tenant_id, code, locale, channel, version, status, subject, body, category, is_mandatory, created_at)
                VALUES
                    (@id, @tenantId, @code, @locale, @channel, @version, @status, @subject, @body, @category, @isMandatory, now())
                RETURNING id, code, locale, channel, version, status, subject, body, category, is_mandatory;
                """);
            Add(insert, "id", newId);
            Add(insert, "tenantId", tenantId);
            Add(insert, "code", existing.Code);
            Add(insert, "locale", existing.Locale);
            Add(insert, "channel", existing.Channel);
            Add(insert, "version", nextVersion);
            Add(insert, "status", nextStatus);
            Add(insert, "subject", (object?)request.Subject ?? DBNull.Value);
            Add(insert, "body", request.Body);
            Add(insert, "category", existing.Category);
            Add(insert, "isMandatory", existing.IsMandatory);

            await using var reader = await insert.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            created = new NotificationTemplateDto(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetString(7),
                reader.GetString(8),
                reader.GetBoolean(9));
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<NotificationTemplateDto>(Error.Conflict(
                "platform.notification_template_conflict",
                "The template was modified concurrently. Please reload and try again."));
        }

        if (_auditLog is not null)
        {
            var before = JsonSerializer.Serialize(new
            {
                id = existing.Id,
                code = existing.Code,
                locale = existing.Locale,
                channel = existing.Channel,
                version = existing.Version,
                status = existing.Status
            }, Json);
            var after = JsonSerializer.Serialize(new
            {
                id = created.Id,
                code = created.Code,
                locale = created.Locale,
                channel = created.Channel,
                version = created.Version,
                status = created.Status
            }, Json);
            await _auditLog.WriteAsync(
                connection,
                transaction,
                new AuditEntry(
                    TenantId: tenantId,
                    UserId: _userContext?.UserId,
                    EntityType: "notification_template",
                    EntityId: created.Id,
                    Action: "notification_template.version_created",
                    Before: before,
                    After: after,
                    ChangedFields: ["subject", "body", "status", "version"]),
                cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(created);
    }

    private static async Task<Guid?> InsertNotificationAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        NotificationIntent intent,
        NotificationRecipient recipient,
        TemplateRow template,
        string title,
        string body,
        string link,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            INSERT INTO platform.notifications
                (id, tenant_id, intent_id, recipient_id, template_code, category, title, body, link,
                 entity_type, entity_id, project_id, module_code, priority, dedupe_key, params)
            VALUES
                (@id, @tenantId, @intentId, @recipientId, @templateCode, @category, @title, @body, @link,
                 @entityType, @entityId, @projectId, @moduleCode, @priority, @dedupeKey, @params::jsonb)
            ON CONFLICT (tenant_id, intent_id, recipient_id) DO NOTHING
            RETURNING id;
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "intentId", intent.IntentId);
        Add(command, "recipientId", recipient.UserId);
        Add(command, "templateCode", template.Code);
        Add(command, "category", template.Category);
        Add(command, "title", title);
        Add(command, "body", body);
        Add(command, "link", string.IsNullOrEmpty(link) ? (object)DBNull.Value : link);
        Add(command, "entityType", (object?)intent.EntityType ?? DBNull.Value);
        Add(command, "entityId", (object?)intent.EntityId ?? DBNull.Value);
        Add(command, "projectId", (object?)intent.ProjectId ?? DBNull.Value);
        Add(command, "moduleCode", (object?)intent.ModuleCode ?? DBNull.Value);
        Add(command, "priority", intent.Priority);
        Add(command, "dedupeKey", (object?)intent.DedupeKey ?? DBNull.Value);
        Add(command, "params", JsonSerializer.Serialize(parameters, Json));

        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull ? null : (Guid)value;
    }

    private static async Task InsertInAppDeliveryAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid notificationId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            INSERT INTO platform.notification_deliveries
                (id, tenant_id, notification_id, channel, status, sent_at, delivered_at)
            VALUES (@id, @tenantId, @notificationId, 'in_app', 'delivered', @now, @now)
            ON CONFLICT (notification_id, channel) DO NOTHING;
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "notificationId", notificationId);
        Add(command, "now", now);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> InsertEmailDeliveryAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid notificationId,
        NotificationIntent intent,
        TemplateRow template,
        NotificationRecipient recipient,
        IReadOnlyDictionary<(Guid, string, string), PreferenceRow> preferences,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var mandatory = NotificationRules.IsMandatory(template.Category);
        var hasPreference = preferences.TryGetValue(
            (recipient.UserId, template.Category, "email"), out var preference);
        // Opt-out model: a missing preference row means the channel stays enabled.
        var preferenceEnabled = !hasPreference || preference!.Enabled;
        // Policy settings never suppress a mandatory channel (BR-PLT-112).
        var enabled = NotificationRules.ChannelAllowed(mandatory, preferenceEnabled);

        // The recipient's own quiet hours apply when set; the platform default applies otherwise.
        var quietHours = hasPreference && preference!.QuietHours is not null
            ? preference.QuietHours
            : QuietHours.Default;

        var quietEnd = mandatory || intent.Priority is "high" or "urgent"
            ? null
            : NotificationRules.QuietHoursEndUtc(quietHours, now, null);

        if (!enabled)
        {
            await using var suppressed = Command(connection, transaction, """
                INSERT INTO platform.notification_deliveries
                    (id, tenant_id, notification_id, channel, status, suppression_reason)
                VALUES (@id, @tenantId, @notificationId, 'email', 'suppressed', 'preference_off')
                ON CONFLICT (notification_id, channel) DO NOTHING;
                """);
            Add(suppressed, "id", Guid.CreateVersion7());
            Add(suppressed, "tenantId", tenantId);
            Add(suppressed, "notificationId", notificationId);
            await suppressed.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }

        await using var queued = Command(connection, transaction, """
            INSERT INTO platform.notification_deliveries
                (id, tenant_id, notification_id, channel, status, next_attempt_at)
            VALUES (@id, @tenantId, @notificationId, 'email', 'queued', @nextAttempt)
            ON CONFLICT (notification_id, channel) DO NOTHING;
            """);
        Add(queued, "id", Guid.CreateVersion7());
        Add(queued, "tenantId", tenantId);
        Add(queued, "notificationId", notificationId);
        Add(queued, "nextAttempt", quietEnd ?? now);
        await queued.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return false;
    }

    private static async Task<bool> ApplyDedupeAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid userId,
        string dedupeKey,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            UPDATE platform.notifications
            SET params = jsonb_set(
                params,
                '{count}',
                to_jsonb(COALESCE((params->>'count')::int, 1) + 1)),
                created_at = now()
            WHERE id = (
                SELECT id FROM platform.notifications
                WHERE recipient_id = @userId AND dedupe_key = @dedupeKey AND read_at IS NULL
                  AND created_at > @windowStart
                ORDER BY created_at DESC
                LIMIT 1)
            RETURNING id;
            """);
        Add(command, "userId", userId);
        Add(command, "dedupeKey", dedupeKey);
        Add(command, "windowStart", now - NotificationRules.DedupeWindow);

        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is not null and not DBNull;
    }

    private static async Task<TemplateRow?> LoadTemplateAsync(
        DbConnection connection,
        DbTransaction transaction,
        string code,
        string? locale,
        string channel,
        CancellationToken cancellationToken)
    {
        var language = string.Equals(locale, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";

        await using var command = Command(connection, transaction, """
            SELECT code, locale, subject, body, category, is_mandatory
            FROM platform.notification_templates
            WHERE code = @code AND channel = @channel AND status = 'active'
              AND locale IN (@locale, 'en', 'ar')
            ORDER BY (tenant_id IS NOT NULL) DESC,
                     (locale = @locale) DESC,
                     version DESC
            LIMIT 1;
            """);
        Add(command, "code", code);
        Add(command, "channel", channel);
        Add(command, "locale", language);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? new TemplateRow(
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetBoolean(5))
            : null;
    }

    private static async Task<IReadOnlyDictionary<(Guid, string, string), PreferenceRow>> LoadPreferencesAsync(
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<(Guid, string, string), PreferenceRow>();

        await using var command = Command(connection, transaction, """
            SELECT user_id, category, channel, enabled, quiet_hours_from, quiet_hours_to
            FROM platform.notification_preferences;
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var hours = reader.IsDBNull(4) || reader.IsDBNull(5)
                ? null
                : new QuietHours(
                    reader.GetFieldValue<TimeOnly>(4),
                    reader.GetFieldValue<TimeOnly>(5));

            result[(reader.GetGuid(0), reader.GetString(1), reader.GetString(2))] =
                new PreferenceRow(reader.GetBoolean(3), hours);
        }

        return result;
    }

    private static string[] ExtractPlaceholders(string template) =>
        System.Text.RegularExpressions.Regex
            .Matches(template, @"\{\{([A-Za-z0-9_]+)\}\}")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static NotificationDto ReadNotification(DbDataReader reader) => new(
        reader.GetGuid(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.GetString(6),
        !reader.IsDBNull(7),
        !reader.IsDBNull(8),
        reader.GetFieldValue<DateTimeOffset>(9),
        reader.IsDBNull(10) ? null : reader.GetString(10),
        reader.IsDBNull(11) ? null : reader.GetGuid(11),
        reader.IsDBNull(12) ? null : reader.GetGuid(12),
        reader.IsDBNull(13) ? null : reader.GetString(13));

    private Guid CurrentTenant()
    {
        if (!_tenantContext.HasTenant)
        {
            throw new InvalidOperationException("A tenant context is required.");
        }

        return _tenantContext.Current.Value;
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static async Task<HashSet<string>> LoadActivePermissionsAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var permissions = new HashSet<string>(StringComparer.Ordinal);
        await using var command = Command(connection, transaction, """
            SELECT DISTINCT p.code
            FROM platform.user_roles ur
            JOIN platform.role_permissions rp
                ON rp.tenant_id = ur.tenant_id AND rp.role_id = ur.role_id
            JOIN platform.permissions p ON p.id = rp.permission_id
            WHERE ur.tenant_id = @tenantId
              AND ur.user_id = @userId
              AND p.deprecated_at IS NULL
              AND (ur.valid_from IS NULL OR ur.valid_from <= current_date)
              AND (ur.valid_to IS NULL OR ur.valid_to >= current_date);
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "userId", userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            permissions.Add(reader.GetString(0));
        }
        return permissions;
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
        command.Parameters.AddWithValue("tenantId", tenantId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static DbCommand Command(DbConnection connection, DbTransaction transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    private static void Add(DbCommand command, string name, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, value));

    private sealed record PreferenceRow(bool Enabled, QuietHours? QuietHours);

    private sealed record ExistingTemplateRow(
        Guid Id,
        Guid? TenantId,
        string Code,
        string Locale,
        string Channel,
        int Version,
        string Status,
        string? Subject,
        string Body,
        string Category,
        bool IsMandatory);

    private sealed record TemplateRow(
        string Code,
        string Locale,
        string? Subject,
        string Body,
        string Category,
        bool IsMandatory);

    private sealed record QueuedEmail(
        Guid DeliveryId,
        Guid NotificationId,
        int Attempts,
        string Title,
        string Body,
        Guid RecipientId);
}
