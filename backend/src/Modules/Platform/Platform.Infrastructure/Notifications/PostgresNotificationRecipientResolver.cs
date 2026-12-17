using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Resolves an active tenant user's email and locale from <c>platform.users</c> inside a
/// tenant-scoped RLS transaction (<c>app.tenant_id</c>) for email notification delivery (PLT-209).
/// </summary>
public sealed class PostgresNotificationRecipientResolver : INotificationRecipientResolver
{
    private readonly string _connectionString;

    public PostgresNotificationRecipientResolver(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
    }

    public async Task<NotificationRecipient?> ResolveAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty)
        {
            return null;
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.AddWithValue("tenantId", NpgsqlDbType.Text, tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        NotificationRecipient? recipient = null;
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, locale, email
                FROM platform.users
                WHERE tenant_id = @tenantId
                  AND id = @userId
                  AND status = 'active'
                LIMIT 1;
                """;
            command.Parameters.AddWithValue("tenantId", NpgsqlDbType.Uuid, tenantId);
            command.Parameters.AddWithValue("userId", NpgsqlDbType.Uuid, userId);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var id = reader.GetGuid(0);
                var locale = reader.IsDBNull(1) ? "ar" : reader.GetString(1);
                var email = reader.GetString(2);
                recipient = new NotificationRecipient(id, locale, email);
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return recipient;
    }
}
