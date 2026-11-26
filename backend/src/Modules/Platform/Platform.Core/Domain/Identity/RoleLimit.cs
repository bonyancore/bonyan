using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Default financial approval limit per role and record type (Spec 01 §4.3: platform.role_limits).
/// </summary>
public sealed class RoleLimit : ITenantScopedEntity
{
    private RoleLimit() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid RoleId { get; private set; }
    public string RecordType { get; private set; } = default!;
    public decimal MaxAmount { get; private set; }
    public bool IsUnlimited { get; private set; }
    public string Currency { get; private set; } = default!;

    public static RoleLimit Create(
        Guid id,
        TenantId tenantId,
        Guid roleId,
        string recordType,
        decimal maxAmount,
        bool isUnlimited,
        string currency)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("RoleLimitId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (roleId == Guid.Empty)
            throw new ArgumentException("RoleId cannot be empty.", nameof(roleId));
        if (string.IsNullOrWhiteSpace(recordType))
            throw new DomainRuleViolation("platform.validation_failed", "RecordType is required.");
        if (maxAmount < 0)
            throw new DomainRuleViolation("platform.validation_failed", "Limit maxAmount must be greater than or equal to 0.");
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new DomainRuleViolation("platform.validation_failed", "Currency must be a 3-letter ISO 4217 code.");

        return new RoleLimit
        {
            Id = id,
            TenantId = tenantId,
            RoleId = roleId,
            RecordType = recordType.Trim(),
            MaxAmount = maxAmount,
            IsUnlimited = isUnlimited,
            Currency = currency.Trim().ToUpperInvariant()
        };
    }
}
