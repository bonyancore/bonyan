using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Resolves the audience of a business event from the tenant's own RBAC data: the active users who
/// hold a permission through a role, inside the assignment window. No fake users, no cross-tenant
/// reads, and one query for the whole audience (PLT-209 §7.2).
/// </summary>
public sealed class PostgresNotificationAudienceResolver : INotificationAudienceResolver
{
    private readonly string _connectionString;

    public PostgresNotificationAudienceResolver(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
    }

    public async Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
        Guid tenantId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode))
        {
            return Array.Empty<Guid>();
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.AddWithValue("tenantId", tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT DISTINCT ur.user_id
            FROM platform.user_roles ur
            JOIN platform.role_permissions rp
                ON rp.tenant_id = ur.tenant_id AND rp.role_id = ur.role_id
            JOIN platform.permissions p ON p.id = rp.permission_id
            JOIN platform.users u ON u.tenant_id = ur.tenant_id AND u.id = ur.user_id
            WHERE ur.tenant_id = @tenantId
              AND p.code = @permissionCode
              AND p.deprecated_at IS NULL
              AND u.status = 'active'
              AND (ur.valid_from IS NULL OR ur.valid_from <= current_date)
              AND (ur.valid_to IS NULL OR ur.valid_to >= current_date)
            ORDER BY ur.user_id;
            """;
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("permissionCode", permissionCode.Trim());

        var users = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            users.Add(reader.GetGuid(0));
        }

        return users;
    }
}
