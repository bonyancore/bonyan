using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Domain.Entitlements;

/// <summary>
/// Subscription plan definition in <c>platform.plans</c> (Spec 17 §4.2, PLT-111).
/// </summary>
public sealed partial class PlatformPlan
{
    private PlatformPlan() { }

    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public int TierRank { get; private set; }
    public bool IsAvailableForNewSubscriptions { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static PlatformPlan Create(
        string code,
        string nameAr,
        string nameEn,
        int tierRank,
        bool isAvailableForNewSubscriptions,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Plan code is required.");
        }

        var normalized = code.Trim().ToLowerInvariant();
        if (!PlanCodeRegex().IsMatch(normalized))
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.ValidationFailed,
                "Plan code must be 2-64 lowercase alphanumeric or hyphen/underscore characters.");
        }

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Both Arabic and English plan names are required.");
        }

        if (tierRank < 1)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Tier rank must be >= 1.");
        }

        return new PlatformPlan
        {
            Code = normalized,
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            TierRank = tierRank,
            IsAvailableForNewSubscriptions = isAvailableForNewSubscriptions,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Update(
        string nameAr,
        string nameEn,
        int tierRank,
        bool isAvailableForNewSubscriptions,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Both Arabic and English plan names are required.");
        }

        if (tierRank < 1)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Tier rank must be >= 1.");
        }

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        TierRank = tierRank;
        IsAvailableForNewSubscriptions = isAvailableForNewSubscriptions;
        UpdatedAt = now;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlanCodeRegex();
}
