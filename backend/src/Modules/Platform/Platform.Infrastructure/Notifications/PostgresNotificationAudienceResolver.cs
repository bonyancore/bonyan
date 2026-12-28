using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Resolves the audience of a business event from the tenant's own RBAC data: the active users who
/// hold a permission through a role, inside the assignment window. When a <c>projectId</c> is
/// provided, the audience is further intersected with active project membership
/// (<c>platform.project_members</c>) unless the user holds <c>platform.project.view_all</c>.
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

    public Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
        Guid tenantId,
        string permissionCode,
        CancellationToken cancellationToken = default) =>
        ResolveUsersWithPermissionAsync(tenantId, permissionCode, projectId: null, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
        Guid tenantId,
        string permissionCode,
        Guid? projectId,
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

        var hasProjectScope = projectId.HasValue && projectId.Value != Guid.Empty;
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = hasProjectScope
            ? """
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
                  AND (
                      EXISTS (
                          SELECT 1
                          FROM platform.project_members pm
                          WHERE pm.tenant_id = ur.tenant_id
                            AND pm.project_id = @projectId
                            AND pm.user_id = ur.user_id
                            AND (pm.ended_on IS NULL OR pm.ended_on >= current_date)
                      )
                      OR EXISTS (
                          SELECT 1
                          FROM platform.user_roles ur_all
                          JOIN platform.role_permissions rp_all
                              ON rp_all.tenant_id = ur_all.tenant_id AND rp_all.role_id = ur_all.role_id
                          JOIN platform.permissions p_all ON p_all.id = rp_all.permission_id
                          WHERE ur_all.tenant_id = ur.tenant_id
                            AND ur_all.user_id = ur.user_id
                            AND p_all.code = 'platform.project.view_all'
                            AND p_all.deprecated_at IS NULL
                            AND (ur_all.valid_from IS NULL OR ur_all.valid_from <= current_date)
                            AND (ur_all.valid_to IS NULL OR ur_all.valid_to >= current_date)
                      )
                  )
                ORDER BY ur.user_id;
                """
            : """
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
        if (hasProjectScope)
        {
            command.Parameters.AddWithValue("projectId", projectId!.Value);
        }

        var users = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            users.Add(reader.GetGuid(0));
        }

        return users;
    }
}
