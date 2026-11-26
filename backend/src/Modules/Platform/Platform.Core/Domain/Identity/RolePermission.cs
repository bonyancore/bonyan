using System.Diagnostics.CodeAnalysis;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Record-level field scope for a role permission grant (Spec 01 §4.3, BR-PLT-15).
/// </summary>
public enum FieldScope
{
    All,
    Own
}

public static class FieldScopeExtensions
{
    public static string ToDbValue(this FieldScope scope) => scope switch
    {
        FieldScope.All => "all",
        FieldScope.Own => "own",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
    };

    public static FieldScope ParseFieldScope(string value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "all" => FieldScope.All,
        "own" => FieldScope.Own,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown FieldScope: '{value}'.")
    };

    public static bool TryParseFieldScope(string? value, out FieldScope scope)
    {
        switch ((value ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "all":
                scope = FieldScope.All;
                return true;
            case "own":
                scope = FieldScope.Own;
                return true;
            default:
                scope = FieldScope.All;
                return false;
        }
    }
}

/// <summary>
/// Role-to-permission grant mapping (Spec 01 §4.3: platform.role_permissions).
/// </summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Domain entity matching Spec 01 §4.3 platform.role_permissions.")]
public sealed class RolePermission : ITenantScopedEntity
{
    private RolePermission() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid RoleId { get; private set; }
    public Guid PermissionId { get; private set; }
    public FieldScope FieldScope { get; private set; } = FieldScope.All;
    public DateTimeOffset CreatedAt { get; private set; }

    public static RolePermission Create(
        Guid id,
        TenantId tenantId,
        Guid roleId,
        Guid permissionId,
        FieldScope fieldScope,
        DateTimeOffset now)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("RolePermissionId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (roleId == Guid.Empty)
            throw new ArgumentException("RoleId cannot be empty.", nameof(roleId));
        if (permissionId == Guid.Empty)
            throw new ArgumentException("PermissionId cannot be empty.", nameof(permissionId));

        return new RolePermission
        {
            Id = id,
            TenantId = tenantId,
            RoleId = roleId,
            PermissionId = permissionId,
            FieldScope = fieldScope,
            CreatedAt = now
        };
    }

    public bool UpdateFieldScope(FieldScope fieldScope)
    {
        if (FieldScope == fieldScope)
        {
            return false;
        }

        FieldScope = fieldScope;
        return true;
    }
}
