using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Tenant role aggregate (Spec 01 §4.3: platform.roles, BR-PLT-14).
/// System roles are seeded per tenant and immutable by tenant administrators.
/// </summary>
public sealed class Role : ITenantScopedEntity
{
    public const string KindSystem = "system";
    public const string KindCustom = "custom";
    public const string AudienceInternal = "internal";
    public const string AudienceExternal = "external";
    public const string TenantAdminCode = "tenant_admin";

    private static readonly Regex CustomCodeRegex = new("^custom\\.[a-z0-9_]{2,50}$", RegexOptions.Compiled);

    private Role() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string? Description { get; private set; }
    public string Kind { get; private set; } = KindCustom;
    public string Audience { get; private set; } = AudienceInternal;
    public bool IsAssignable { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsSystem => string.Equals(Kind, KindSystem, StringComparison.OrdinalIgnoreCase);
    public bool IsExternal => string.Equals(Audience, AudienceExternal, StringComparison.OrdinalIgnoreCase);

    public static Role CreateSystem(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string? description,
        string audience,
        bool isAssignable,
        DateTimeOffset now)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("RoleId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Role code is required.", nameof(code));
        if (audience is not (AudienceInternal or AudienceExternal))
            throw new ArgumentException($"Invalid audience: '{audience}'.", nameof(audience));

        return new Role
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim().ToLowerInvariant(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            Description = description?.Trim(),
            Kind = KindSystem,
            Audience = audience,
            IsAssignable = isAssignable,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Creates a custom tenant role. In Wave 1 (Spec 01 §7.3), custom roles are always internal.
    /// </summary>
    public static Role CreateCustom(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string? description,
        DateTimeOffset now)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("RoleId cannot be empty.", nameof(id));
        tenantId.EnsureValid();

        var normalizedCode = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (!CustomCodeRegex.IsMatch(normalizedCode))
            throw new DomainRuleViolation(
                "platform.validation_failed",
                "Custom role code must match 'custom.<slug>' (lowercase letters, digits, underscores, 2-50 chars).");

        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation(
                "platform.validation_failed",
                "At least one role name (Arabic or English) is required.");

        var resolvedAr = string.IsNullOrWhiteSpace(nameAr) ? nameEn.Trim() : nameAr.Trim();
        var resolvedEn = string.IsNullOrWhiteSpace(nameEn) ? nameAr.Trim() : nameEn.Trim();

        return new Role
        {
            Id = id,
            TenantId = tenantId,
            Code = normalizedCode,
            NameAr = resolvedAr,
            NameEn = resolvedEn,
            Description = description?.Trim(),
            Kind = KindCustom,
            Audience = AudienceInternal,
            IsAssignable = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void EnsureMutable()
    {
        if (IsSystem)
        {
            throw new DomainRuleViolation(
                "platform.role_system_immutable",
                "System role cannot be changed.");
        }
    }

    public void EnsureDeletable()
    {
        if (IsSystem)
        {
            throw new DomainRuleViolation(
                "platform.role_system_immutable",
                "System role cannot be deleted.");
        }
    }

    /// <summary>
    /// Updates display metadata on a custom role. Returns true if any field actually changed.
    /// </summary>
    public bool UpdateMetadata(string? nameAr, string? nameEn, string? description, DateTimeOffset now)
    {
        EnsureMutable();

        var newAr = nameAr is not null ? nameAr.Trim() : NameAr;
        var newEn = nameEn is not null ? nameEn.Trim() : NameEn;
        var newDesc = description is not null ? description.Trim() : Description;

        if (string.IsNullOrWhiteSpace(newAr) && string.IsNullOrWhiteSpace(newEn))
        {
            throw new DomainRuleViolation(
                "platform.validation_failed",
                "At least one role name (Arabic or English) is required.");
        }

        if (string.Equals(NameAr, newAr, StringComparison.Ordinal)
            && string.Equals(NameEn, newEn, StringComparison.Ordinal)
            && string.Equals(Description, newDesc, StringComparison.Ordinal))
        {
            return false;
        }

        NameAr = newAr;
        NameEn = newEn;
        Description = newDesc;
        UpdatedAt = now;
        return true;
    }

    /// <summary>
    /// Platform-owned template reconciliation for system roles only.
    /// Returns true if any platform-owned metadata field drifted and was updated.
    /// </summary>
    public bool ReconcileSystemMetadata(
        string nameAr,
        string nameEn,
        string? description,
        string audience,
        bool isAssignable,
        DateTimeOffset now)
    {
        if (!IsSystem)
        {
            throw new InvalidOperationException("ReconcileSystemMetadata can only be invoked on system roles.");
        }

        var trimmedAr = nameAr.Trim();
        var trimmedEn = nameEn.Trim();
        var trimmedDesc = description?.Trim();

        if (string.Equals(NameAr, trimmedAr, StringComparison.Ordinal)
            && string.Equals(NameEn, trimmedEn, StringComparison.Ordinal)
            && string.Equals(Description, trimmedDesc, StringComparison.Ordinal)
            && string.Equals(Audience, audience, StringComparison.Ordinal)
            && IsAssignable == isAssignable)
        {
            return false;
        }

        NameAr = trimmedAr;
        NameEn = trimmedEn;
        Description = trimmedDesc;
        Audience = audience;
        IsAssignable = isAssignable;
        UpdatedAt = now;
        return true;
    }
}
