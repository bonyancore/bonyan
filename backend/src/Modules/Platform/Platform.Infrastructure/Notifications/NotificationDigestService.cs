using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// PLT-209 Phase 6 (decision D4): one daily summary per user per local day. It counts the user's
/// unread notifications that their own preference marks as `daily`, leaves out the mandatory
/// categories and urgent items, and enqueues one digest intent. The intent id is derived from the
/// user and the local date, so a replay in the same day cannot create a second digest.
/// </summary>
public sealed class NotificationDigestService
{
    private readonly string _connectionString;
    private readonly INotificationSender _sender;
    private readonly ITenantSetter _tenantSetter;

    public NotificationDigestService(
        IConfiguration configuration,
        INotificationSender sender,
        ITenantSetter tenantSetter)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _sender = sender ?? throw new ArgumentNullException(nameof(sender));
        _tenantSetter = tenantSetter ?? throw new ArgumentNullException(nameof(tenantSetter));
    }

    /// <summary>Returns how many digest intents were accepted for the tenant and local day.</summary>
    public async Task<int> RunAsync(
        Guid tenantId,
        DateOnly localDate,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            return 0;
        }

        var pending = await LoadEligibleCountsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (pending.Count == 0)
        {
            return 0;
        }

        var sent = 0;
        using var tenantScope = _tenantSetter.BeginScope(TenantId.From(tenantId));

        foreach (var (userId, count) in pending)
        {
            var intentId = NotificationRules.DigestIntentId(userId, localDate);
            if (await ExistsAsync(tenantId, intentId, userId, cancellationToken).ConfigureAwait(false))
            {
                // This local day already has its digest. The database uniqueness stays the final
                // guard against a concurrent second worker.
                continue;
            }

            var intent = new NotificationIntent(
                IntentId: intentId,
                TemplateCode: NotificationDigestTemplateCode,
                Recipients: [new NotificationRecipient(userId)],
                Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["count"] = count,
                    ["date"] = localDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                },
                Link: "/notifications",
                EntityType: "notification_digest",
                Priority: "normal",
                DedupeKey: NotificationRules.DigestKey(userId, localDate),
                ModuleCode: "platform");

            await _sender.EnqueueAsync(intent, cancellationToken).ConfigureAwait(false);
            sent++;
        }

        return sent;
    }

    public const string NotificationDigestTemplateCode = "digest.daily";

    private async Task<bool> ExistsAsync(
        Guid tenantId,
        Guid intentId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM platform.notifications
            WHERE tenant_id = @tenantId AND intent_id = @intentId AND recipient_id = @userId
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("intentId", intentId);
        command.Parameters.AddWithValue("userId", userId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    private async Task<IReadOnlyList<(Guid UserId, int Count)>> LoadEligibleCountsAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT n.recipient_id, count(*)::int
            FROM platform.notifications n
            JOIN platform.notification_preferences p
                ON p.tenant_id = n.tenant_id
               AND p.user_id = n.recipient_id
               AND p.category = n.category
               AND p.enabled
            WHERE n.tenant_id = @tenantId
              AND p.digest_mode = 'daily'
              AND n.category <> ALL (@excludedCategories)
              AND n.priority NOT IN ('high', 'urgent')
              AND n.read_at IS NULL
              AND n.archived_at IS NULL
              AND n.template_code <> @digestTemplate
              AND n.created_at >= now() - interval '24 hours'
            GROUP BY n.recipient_id
            ORDER BY n.recipient_id;
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("excludedCategories", NotificationRules.DigestExcludedCategories);
        command.Parameters.AddWithValue("digestTemplate", NotificationDigestTemplateCode);

        var result = new List<(Guid, int)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add((reader.GetGuid(0), reader.GetInt32(1)));
        }

        return result;
    }
}
