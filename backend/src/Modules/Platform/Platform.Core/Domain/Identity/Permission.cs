using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Master permission catalogue entry (Spec 01 §4.3: platform.permissions).
/// Global, non-tenant-scoped, read-only to the application runtime role.
/// </summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Domain entity matching Spec 01 §4.3 platform.permissions.")]
public sealed class Permission
{
    private static readonly Regex CodeRegex = new("^[a-z_]+\\.[a-z_]+\\.[a-z_]+$", RegexOptions.Compiled);

    private Permission() { } // For EF Core

    public Guid Id { get; private set; }
    public string Code { get; private set; } = default!;
    public string Module { get; private set; } = default!;
    public string Resource { get; private set; } = default!;
    public string Action { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string Description { get; private set; } = default!;
    public bool IsAmountLimited { get; private set; }
    public bool IsProjectScoped { get; private set; }
    public bool IsSensitive { get; private set; }
    public string MinPlan { get; private set; } = "starter";
    public string Release { get; private set; } = "R1";
    public DateTimeOffset? DeprecatedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsDeprecated => DeprecatedAt.HasValue;

    public static Permission Create(
        Guid id,
        string code,
        string module,
        string resource,
        string action,
        string nameAr,
        string nameEn,
        string description,
        bool isAmountLimited = false,
        bool isProjectScoped = false,
        bool isSensitive = false,
        string minPlan = "starter",
        string release = "R1",
        DateTimeOffset? createdAt = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("PermissionId cannot be empty.", nameof(id));
        if (string.IsNullOrWhiteSpace(code) || !CodeRegex.IsMatch(code))
            throw new ArgumentException($"Invalid permission code format: '{code}'.", nameof(code));
        if (string.IsNullOrWhiteSpace(module))
            throw new ArgumentException("Module is required.", nameof(module));
        if (string.IsNullOrWhiteSpace(resource))
            throw new ArgumentException("Resource is required.", nameof(resource));
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("Action is required.", nameof(action));

        return new Permission
        {
            Id = id,
            Code = code.Trim(),
            Module = module.Trim(),
            Resource = resource.Trim(),
            Action = action.Trim(),
            NameAr = string.IsNullOrWhiteSpace(nameAr) ? nameEn.Trim() : nameAr.Trim(),
            NameEn = nameEn.Trim(),
            Description = description.Trim(),
            IsAmountLimited = isAmountLimited,
            IsProjectScoped = isProjectScoped,
            IsSensitive = isSensitive,
            MinPlan = string.IsNullOrWhiteSpace(minPlan) ? "starter" : minPlan.Trim(),
            Release = string.IsNullOrWhiteSpace(release) ? "R1" : release.Trim(),
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow
        };
    }
}
