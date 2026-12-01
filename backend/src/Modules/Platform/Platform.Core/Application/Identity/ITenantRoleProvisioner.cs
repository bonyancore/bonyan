namespace Construction.Platform.Core.Application.Identity;

public sealed record ReconciliationResult(
    int RolesAdded,
    int RolesMetadataUpdated,
    int GrantsAdded,
    int GrantsScopeUpdated,
    int GrantsRemoved,
    bool PermissionsVersionIncremented)
{
    public int TotalMutations => RolesAdded + RolesMetadataUpdated + GrantsAdded + GrantsScopeUpdated + GrantsRemoved;
    public int AuthorizationMutations => GrantsAdded + GrantsScopeUpdated + GrantsRemoved;
}

/// <summary>
/// Thrown when required official or template-referenced permissions are missing or deprecated in platform.permissions.
/// </summary>
public sealed class MissingPermissionCatalogueException : Exception
{
    public MissingPermissionCatalogueException(string message) : base(message) { }
}

/// <summary>
/// Thrown when a tenant contains a custom role whose code collides with a reserved system role code.
/// </summary>
public sealed class SystemRoleCodeCollisionException : Exception
{
    public SystemRoleCodeCollisionException(Guid tenantId, string roleCode)
        : base($"Tenant '{tenantId}' contains a custom role with reserved system role code '{roleCode}'.")
    {
        TenantId = tenantId;
        RoleCode = roleCode;
    }

    public Guid TenantId { get; }
    public string RoleCode { get; }
}

/// <summary>
/// Provisions and reconciles the 16 platform system roles and their authoritative grants for a tenant.
/// </summary>
public interface ITenantRoleProvisioner
{
    Task<ReconciliationResult> ProvisionTenantAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<ReconciliationResult> ReconcileTenantSystemRolesAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
