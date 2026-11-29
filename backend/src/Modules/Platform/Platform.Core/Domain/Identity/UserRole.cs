using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// User-to-role assignment with optional acting validity window (Spec 01 §4.3: platform.user_roles).
/// </summary>
public sealed class UserRole : ITenantScopedEntity
{
    private UserRole() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid UserId { get; private set; }
    public Guid RoleId { get; private set; }
    public DateOnly? ValidFrom { get; private set; }
    public DateOnly? ValidTo { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }
    public Guid? AssignedBy { get; private set; }

    public static UserRole Create(
        Guid id,
        TenantId tenantId,
        Guid userId,
        Guid roleId,
        DateOnly? validFrom,
        DateOnly? validTo,
        DateTimeOffset assignedAt,
        Guid? assignedBy)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("UserRoleId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (userId == Guid.Empty)
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        if (roleId == Guid.Empty)
            throw new ArgumentException("RoleId cannot be empty.", nameof(roleId));

        if (validFrom.HasValue && validTo.HasValue && validTo.Value < validFrom.Value)
        {
            throw new DomainRuleViolation(
                "platform.validation_failed",
                "Role assignment validTo must be greater than or equal to validFrom.");
        }

        return new UserRole
        {
            Id = id,
            TenantId = tenantId,
            UserId = userId,
            RoleId = roleId,
            ValidFrom = validFrom,
            ValidTo = validTo,
            AssignedAt = assignedAt,
            AssignedBy = assignedBy
        };
    }

    public bool IsActiveOn(DateOnly date) =>
        (!ValidFrom.HasValue || ValidFrom.Value <= date)
        && (!ValidTo.HasValue || ValidTo.Value >= date);
}
