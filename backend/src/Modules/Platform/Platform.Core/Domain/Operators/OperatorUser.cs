using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Domain.Operators;

/// <summary>
/// Control-plane operator user in <c>platform.operator_users</c> (Spec 00 §3.8, Spec 17 §4.3, PLT-111).
/// Never tenant-scoped; authenticates strictly via <c>aud=operator</c> JWT with mandatory TOTP MFA.
/// </summary>
public sealed class OperatorUser
{
    private OperatorUser() { }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = default!;
    public string? FullNameAr { get; private set; }
    public string? FullNameEn { get; private set; }
    public string PasswordHash { get; private set; } = default!;
    public bool MfaEnabled { get; private set; }
    public byte[]? MfaSecretEnc { get; private set; }
    public long? MfaLastUsedStep { get; private set; }
    public string Status { get; private set; } = "active";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static OperatorUser Create(
        Guid id,
        string email,
        string? fullNameAr,
        string? fullNameEn,
        string passwordHash,
        DateTimeOffset now)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Operator id cannot be empty.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Email and password hash are required.");
        }

        return new OperatorUser
        {
            Id = id,
            Email = email.Trim().ToLowerInvariant(),
            FullNameAr = fullNameAr?.Trim(),
            FullNameEn = fullNameEn?.Trim(),
            PasswordHash = passwordHash,
            MfaEnabled = false,
            Status = "active",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void SetPendingMfaSecret(byte[] encryptedSecret, DateTimeOffset now)
    {
        if (MfaEnabled)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.OperatorMfaAlreadyEnrolled, "MFA is already active.");
        }

        if (encryptedSecret is null || encryptedSecret.Length == 0)
        {
            throw new ArgumentException("Encrypted MFA secret cannot be empty.", nameof(encryptedSecret));
        }

        MfaSecretEnc = encryptedSecret;
        UpdatedAt = now;
    }

    public void ActivateMfa(long verifiedStep, DateTimeOffset now)
    {
        if (MfaEnabled)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.OperatorMfaAlreadyEnrolled, "MFA is already active.");
        }

        if (MfaSecretEnc is null || MfaSecretEnc.Length == 0)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.OperatorMfaNotEnrolled, "MFA secret has not been enrolled yet.");
        }

        MfaEnabled = true;
        MfaLastUsedStep = verifiedStep;
        UpdatedAt = now;
    }

    public void RecordMfaStepUsed(long step, DateTimeOffset now)
    {
        if (MfaLastUsedStep.HasValue && step <= MfaLastUsedStep.Value)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.OperatorMfaInvalidCode, "TOTP code has already been used.");
        }

        MfaLastUsedStep = step;
        UpdatedAt = now;
    }
}

public sealed class OperatorRoleAssignment
{
    private OperatorRoleAssignment() { }

    public Guid OperatorUserId { get; private set; }
    public string RoleCode { get; private set; } = default!;
    public DateTimeOffset CreatedAt { get; private set; }

    public static OperatorRoleAssignment Create(Guid operatorUserId, string roleCode, DateTimeOffset now)
    {
        if (operatorUserId == Guid.Empty)
        {
            throw new ArgumentException("Operator user id cannot be empty.", nameof(operatorUserId));
        }

        var normalized = roleCode?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!OperatorPermissionCatalog.IsKnownRole(normalized))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, $"Unknown operator role '{roleCode}'.");
        }

        return new OperatorRoleAssignment
        {
            OperatorUserId = operatorUserId,
            RoleCode = normalized,
            CreatedAt = now
        };
    }
}

/// <summary>
/// Authoritative operator role and permission catalogue (Spec 17 §2, §10, PLT-111).
/// </summary>
public static class OperatorPermissionCatalog
{
    public const string RoleSuperAdmin = "super_admin";
    public const string RoleSales = "operator_sales";
    public const string RoleSupport = "operator_support";
    public const string RoleFde = "operator_fde";
    public const string RoleFinance = "operator_finance";

    public const string TenantRead = "operator.tenant.read";
    public const string TenantCreate = "operator.tenant.create";
    public const string EntitlementGrant = "operator.entitlement.grant";
    public const string CatalogManage = "operator.catalog.manage";

    private static readonly Dictionary<string, string[]> RolePermissions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [RoleSuperAdmin] = [TenantRead, TenantCreate, EntitlementGrant, CatalogManage],
            [RoleSales] = [TenantRead, TenantCreate, EntitlementGrant],
            [RoleSupport] = [TenantRead],
            [RoleFde] = [TenantRead],
            [RoleFinance] = [TenantRead]
        };

    public static bool IsKnownRole(string roleCode) =>
        !string.IsNullOrWhiteSpace(roleCode) && RolePermissions.ContainsKey(roleCode);

    public static IReadOnlyList<string> GetPermissionsForRoles(IEnumerable<string> roles) =>
        roles
            .Where(r => RolePermissions.ContainsKey(r))
            .SelectMany(r => RolePermissions[r])
            .Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
}
